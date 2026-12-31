#requires -Version 7.4
# StageHostDll 可传本机刚编译的启动器程序集路径，只调用纯参数、清单和回执校验函数，不执行入口、不读取实例。
# 无参数时仅验证两端热更清单和安装脚本的独立白名单。返回 string 测试摘要，异常中止。
[CmdletBinding()]
param([string]$StageHostDll)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$repo=[IO.Path]::GetFullPath("$PSScriptRoot/../..")
$ops="$repo/Server/Ops"

# script 是脚本路径，name 是函数名称。仅返回指定函数的 scriptblock，绝不执行发布脚本本身。
function Get-SampleFunction([string]$script,[string]$name){
    $tokens=$errors=$null
    $ast=[Management.Automation.Language.Parser]::ParseFile($script,[ref]$tokens,[ref]$errors)
    if($errors){throw "脚本解析失败 $script"}
    $fn=$ast.Find({param($node) $node -is [Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -ceq $name},$false)
    if(!$fn){throw "清单校验函数缺失 $name"}
    return [scriptblock]::Create($fn.Extent.Text)
}
foreach($name in 'Build','Switch'){
    . (Get-SampleFunction "$repo/Tools/Hotfix/$name.ps1" 'Assert-LiveLayout')
    $old=@('Start.cmd','DeliveryKey.json','StageHost.exe')+@(1..464 | ForEach-Object {"data$_"})
    $new=$old+@('GoldMakeup.ps1','GoldMakeup.cmd')
    foreach($example in @(
        @{ok=$true;files=$old},@{ok=$true;files=$new},
        @{ok=$false;files=$old+'GoldMakeup.cmd'},
        @{ok=$false;files=$old[1..466]+'GoldMakeup.ps1'},
        @{ok=$false;files=$old+@('GoldMakeup.ps1','Unknown.cmd')},
        @{ok=$false;files=$old+@('GoldMakeup.cmd','GoldMakeup.cmd')},
        @{ok=$false;files=$old+@('GoldMakeup.cmd','goldmakeup.ps1')})){
        $lines=[string[]]@($example.files|ForEach-Object {('a'*64)+'  '+$_})
        $accepted=$true
        try { Assert-LiveLayout $lines } catch { $accepted=$false }
        if ($accepted -ne $example.ok){throw "清单未拒绝不完整组件或拒绝了历史包 $name"}
    }
}
$files=@{}
foreach($fn in 'Resolve-StagePath','Add-StageFile','Add-StageGoldMakeup'){
    . (Get-SampleFunction "$ops/StagePack.ps1" $fn)
}
Add-StageGoldMakeup $ops
if($files.Count -ne 2){throw '补偿脚本白名单项数错误'}
foreach($name in 'GoldMakeup.ps1','GoldMakeup.cmd'){
    if ($files[$name].Hash -ine (Get-FileHash -LiteralPath "$ops/$name").Hash){throw "源文件摘要不一致 $name"}
}
'通过开发机、目标机历史与当前热更清单、两件补偿脚本原始摘要及缺件替换拒绝检查。'
if (!$StageHostDll){ return }

# 只加载给出的本机测试构建程序集，以下方法均为无 IO 的纯函数。
$type=[Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $StageHostDll).Path).GetType('AstralOath.Ops.Program',$true)
$check=$type.GetMethod('CheckStageLayout',[Reflection.BindingFlags]'NonPublic,Static')
$validate=$type.GetMethod('IsGoldCommand',[Reflection.BindingFlags]'NonPublic,Static')
if (!$check -or !$validate){throw '缺少启动器校验函数'}
$extra='Start.cmd','PublicIp.txt','Game/Acme/lego.exe','Game/Acme/LICENSE'
$live=$extra+@('GoldMakeup.ps1','GoldMakeup.cmd')
foreach($sample in @(
    @{files=@();live=$false;ok=$true},@{files=$live;live=$true;ok=$true},
    @{files=$live+'DeliveryKey.json';live=$true;ok=$true},
    @{files=$extra+'DeliveryKey.json';live=$true;ok=$false},
    @{files=$extra+@('GoldMakeup.cmd','Unknown.ps1');live=$true;ok=$false},
    @{files=$live;live=$false;ok=$false})){
    $map=[Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
    foreach($item in (1..462)+$sample.files){$map.Add([string]$item,'a'*64)}
    $accepted=$true
    try { $check.Invoke($null,@($map,$sample.live)) }
    catch { if ($_.Exception.GetBaseException() -isnot [IO.InvalidDataException]){throw};$accepted=$false }
    if ($sample.ok -ne $accepted){throw '正式包与预演包脚本边界校验异常'}
}
foreach($cmd in 'preview',('apply '+('b'*64)),'apply','preview x',('apply '+('C'*64)),'preview --live','other'){
    $arguments=[string[]]@('--gold-makeup')+($cmd -split ' ')
    $accepted=$validate.Invoke($null,(,[string[]]$arguments))
    if ($accepted -ne ($cmd -ceq 'preview' -or $cmd -ceq ('apply '+('b'*64)))){throw '启动器补偿参数边界错误'}
}
'通过启动器清单 6 项、预览与执行参数 7 项纯函数检查。'
# 汇总必须来自目标区服与本次确认的摘要。保留 64 位以外的金额，绝不把原始额外字段送回用户。
$summary=$type.GetMethod('GoldSummary',[Reflection.BindingFlags]'NonPublic,Static')
if(!$summary){throw '缺少汇总校验函数'}
$inputData=@{realmId='undying-memory';mode='apply';previewHash='c'*64;firstDoubleRevision=6;
    players=20;battles=25;sweeps=18;sweepRuns=144;issuedPlayers=3;privateField='hidden-test';
    totalGold='999999999999999999999999';remainingGold='0';issuedGold='999999999999999999999999'}
$arguments=[string[]]@('--gold-makeup','apply',('c'*64))
foreach ($key in 'valid','realmId','mode','previewHash','issuedGold'){
    $row=$inputData.Clone()
    if($key -ne 'valid'){$row[$key]=('f'*64)}
    $accepted=$true
    try {
        $json=$summary.Invoke($null,@([string]($row|ConvertTo-Json -Compress),[string[]]$arguments))
        if ($json.Contains('hidden-test') -or !$json.Contains('999999999999999999999999')){throw '输出含多余数据或丢失金额精度'}
    } catch {
        if ($_.Exception.GetBaseException() -isnot [IO.InvalidDataException]){throw}
        $accepted=$false
    }
    if ($accepted -ne ($key -eq 'valid')){throw "回执未核对 $key"}
}
'通过回执字段过滤、超大金额、拒绝跨区、错误模式、摘要不匹配和畸形金额检查。'
# 用纯构造函数确认命令行、运行时和 31 分钟外层时限。只构造启动参数，不创建任何进程。
$deadline=$type.GetField('GoldCommandMinutes',[Reflection.BindingFlags]'NonPublic,Static')
$invocation=$type.GetMethod('GoldStartInfo',[Reflection.BindingFlags]'NonPublic,Static')
if (!$deadline -or $deadline.GetRawConstantValue() -ne 31 -or !$invocation){throw '补偿命令外层时限或构造函数未同步'}
foreach ($action in 'preview',('apply '+('b'*64))) {
    $request=[string[]](@('--gold-makeup')+($action -split ' '))
    $start=$invocation.Invoke($null,@($request,'simulated-value'))
    if ([IO.Path]::GetFileName($start.FileName) -cne 'dotnet.exe' -or
        [IO.Path]::GetFileName($start.ArgumentList[0]) -cne 'AstralOath.Server.dll' -or
        ($start.ArgumentList|Select-Object -Skip 1) -join ' ' -cne "mail gold-makeup $action" -or
        $start.Environment['ConnectionStrings__MySql'] -cne 'simulated-value' -or
        !$start.CreateNoWindow -or !$start.RedirectStandardError -or !$start.RedirectStandardOutput -or $start.UseShellExecute) {
        throw "补偿命令参数或执行环境异常 $action"
    }
}
'通过 31 分钟时限及预览、确认参数检查，未调用真实服务端。'
