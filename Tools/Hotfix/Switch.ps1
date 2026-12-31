#requires -Version 5.1
# Mode 为预检、发布或旧版离线恢复。在线发布只提交本地指针，不启动或停止服务。
[CmdletBinding()]
param([Parameter(Mandatory)][ValidateSet('Preflight','Apply','Rollback')][string]$Mode)
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
$desktop=[Environment]::GetFolderPath("DesktopDirectory")
$state=[IO.Path]::Combine([Environment]::GetFolderPath("CommonApplicationData"),"AstralOathLive")
$origin=$state
$appliedFile="$state\Applied.txt"
$activeFile="$state\Active.txt"
$release="$state\Releases\R@Target@"
$new="$desktop\@HostFolder@"
$backup="$state\R@Previous@BeforeR@Target@"
$stage="$state\R@Target@Pending"
$journal="$state\HotfixChange.txt"
$prior='@OldReceipt@'
$next='@NewReceipt@'
if($prior -cnotmatch '^[0-9a-f]{64}$' -or $next -cnotmatch '^[0-9a-f]{64}$'){throw '请通过 Export.ps1 生成传输目录再执行。'}
$utf=New-Object Text.UTF8Encoding($false)
$gate=$null
$writer=$null
$step='离线检查'

# path（string）为本机绝对路径。返回 void，拒绝链接、联接点和远程路径。
function Assert-LocalPath([string]$path) {
    if($path -notmatch '^[A-Za-z]:\\[^:]+$'){throw 'local'}
    for($p=[IO.Path]::GetFullPath($path);$p;$p=[IO.Path]::GetDirectoryName($p)){
        if(([IO.File]::Exists($p) -or [IO.Directory]::Exists($p)) -and ([IO.File]::GetAttributes($p) -band [IO.FileAttributes]::ReparsePoint)){throw 'link'}
    }
}
# path（string）为文件，hash（string）为预期 SHA-256。返回 void，确认文件没有被替换。
function Assert-Sum([string]$path,[string]$hash) {
    Assert-LocalPath $path
    if($hash -cnotmatch '^[0-9a-f]{64}$'){throw 'digest'}
    # 从其他 PowerShell 宿主启动的 Windows PowerShell 可能没有加载 Get-FileHash。
    $sha=[Security.Cryptography.SHA256]::Create()
    $stream=$null
    try{
        $stream=[IO.File]::OpenRead($path)
        if([BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-','') -ine $hash){throw 'digest'}
    }finally{if($stream){$stream.Dispose()};$sha.Dispose()}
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
# dir（string）为程序目录，pin（string）为程序清单摘要。返回 void，在执行启动器前核对程序及依赖。
function Assert-Program([string]$dir,[string]$pin) {
    Assert-Sum "$dir\Files.sha256" $pin
    $lines=[IO.File]::ReadAllLines("$dir\Files.sha256")
    Assert-LiveLayout $lines
    foreach($line in $lines){Assert-Sum "$dir\$($line.Substring(66))" $line.Substring(0,64)}
}
# root（string）为交付目录，hash（string）为交付回执摘要。返回 void，使用原有公钥验证双端签名、全部文件和回放身份。
function Assert-Delivery([string]$root,[string]$hash) {
    Assert-Sum "$root\Delivery.json" $hash
    & "$new\StageHost.exe" --check-delivery $root "$new\DeliveryKey.json" *> $null
    if($LASTEXITCODE){throw 'delivery check'}
}
# online 为真时仅预备新增文件。完整组装时通过硬链接复用旧文件，全程只读旧版。
function New-Stage([bool]$online) {
    Assert-Sum "$origin\Delivery.json" $prior
    Assert-Sum "$PSScriptRoot\Delivery.json" $next
    $index=@{}
    $before=[IO.File]::ReadAllText("$origin\Delivery.json")|ConvertFrom-Json
    $after=[IO.File]::ReadAllText("$PSScriptRoot\Delivery.json")|ConvertFrom-Json
    if($before.contentVersion -ne [int]'@Previous@' -or $after.contentVersion -ne [int]'@Target@' -or $after.archiveId -cne $before.archiveId){throw 'version'}
    foreach($row in $before.files){
        if($row.path -notmatch '^(Windows|AndroidEtc2)/[a-zA-Z0-9_./-]+$' -or $row.path.Contains('..')){throw 'old path'}
        $index[$row.sha256]=$row.path
    }
    foreach($row in $after.files){
        $path=$row.path
        $hash=$row.sha256
        if($path -notmatch '^(Windows|AndroidEtc2)/[a-zA-Z0-9_./-]+$' -or $path.Contains('..') -or $hash -cnotmatch '^[0-9a-f]{64}$'){throw 'new path'}
        $shared=$index.ContainsKey($hash)
        if($online -and $shared){continue}
        $to="$stage\Content\$path"
        Assert-LocalPath $to
        if(!$shared){Assert-Sum "$PSScriptRoot\Payload\$hash" $hash}
        if([IO.File]::Exists($to)){
            if(!$shared){Assert-Sum $to $hash}
            continue
        }
        [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($to))
        if($shared){
            $from="$origin\Content\$($index[$hash])"
            Assert-LocalPath $from
            New-Item -ItemType HardLink -Path $to -Target $from -ErrorAction Stop|Out-Null
        }else{
            $from="$PSScriptRoot\Payload\$hash"
            $temp="$stage\$([guid]::NewGuid().ToString('N')).part"
            [IO.File]::Copy($from,$temp)
            Assert-Sum $temp $hash
            [IO.File]::Move($temp,$to)
        }
    }
    Assert-LocalPath "$stage\Delivery.json"
    if(![IO.File]::Exists("$stage\Delivery.json")){
        $temp="$stage\$([guid]::NewGuid().ToString('N')).part"
        [IO.File]::Copy("$PSScriptRoot\Delivery.json",$temp)
        [IO.File]::Move($temp,"$stage\Delivery.json")
    }
    Assert-Sum "$stage\Delivery.json" $next
}
# 仅已启动的新版正式服可以确认发布。不要将上次写入的回执当作正在运行的证明。
function Assert-Running {
    Assert-LocalPath "$state\Run.lock"
    try { $probe=[IO.File]::Open("$state\Run.lock",'Open','ReadWrite','None') }
    catch [IO.IOException] {
        if(($_.Exception.HResult -band 65535) -in 32,33){return}
        throw
    }
    $probe.Dispose()
    throw 'not running'
}
function Read-Version([string]$file) {
    Assert-LocalPath $file
    $value=[IO.File]::ReadAllText($file).TrimEnd([char[]]@("`r","`n"))
    if($value -cnotmatch '\A(0|[1-9][0-9]{0,9})\z'){throw 'invalid pointer'}
    return [int]$value
}
function Publish-Online {
    $script:step='在线发布不允许降级，请将修复内容发布为更高版本'
    if($Mode -eq 'Rollback'){throw 'no downgrade'}
    $script:step='请先启动新版正式服并等待资源就绪，检查是否存在旧版未完成的切换'
    if([IO.File]::Exists($journal)){throw 'unfinished transition'}
    Assert-Running
    Assert-LocalPath $release
    Assert-LocalPath $activeFile
    $current=Read-Version $appliedFile
    $requested=if([IO.File]::Exists($activeFile)){Read-Version $activeFile}else{0}
    $script:step='检查服务器已生效版本与当前待发布版本，禁止覆盖其他批次'
    if($current -eq [int]'@Target@' -and $requested -eq $current){
        Assert-Sum "$release\Delivery.json" $next
        Write-Host '服务器已确认 R@Target@，无需重复发布。'
        return
    }
    if($current -ne [int]'@Previous@' -or $requested -notin @(0,$current,[int]'@Target@')){throw 'version conflict'}
    $previous="$state\Releases\R@Previous@"
    Assert-LocalPath $previous
    if([IO.Directory]::Exists($previous)){$script:origin=$previous}
    Assert-Sum "$origin\Delivery.json" $prior
    $script:step='核对正式服启动器和增量文件，请确认已安装在线发布升级包'
    Assert-Program $new '@ProgramHash@'
    if(![IO.Directory]::Exists($release)){
        if($requested -eq [int]'@Target@'){throw 'missing release'}
        New-Stage ($Mode -eq 'Preflight')
        if($Mode -eq 'Preflight'){
            Write-Host '增量预检通过。保持正式服运行，双击 Apply.cmd 完成验签并发布。'
            return
        }
        $script:step='验证双端签名和全量资源'
        Write-Host '正在校验双端发布目录，当前资源仍可使用。'
        Assert-Delivery $stage $next
        [void][IO.Directory]::CreateDirectory("$state\Releases")
        [IO.Directory]::Move($stage,$release)
    }else{
        # 上次发布在写入指针或等待回执时中断，只复用经过核对的完整目录。
        Assert-Delivery $release $next
        if($Mode -eq 'Preflight'){Write-Host '已有通过校验的发布目录。';return}
    }
    $script:step='原子提交发布请求'
    Assert-Running
    if($requested -ne [int]'@Target@'){
        if((Read-Version $appliedFile) -ne $current){throw 'server changed'}
        $temp="$state\Hotfix-$([guid]::NewGuid().ToString('N')).tmp"
        [IO.File]::WriteAllText($temp,'@Target@',$utf)
        if([IO.File]::Exists($activeFile)){
            if((Read-Version $activeFile) -ne $requested){throw 'pointer changed'}
            [IO.File]::Replace($temp,$activeFile,"$temp.bak")
            [IO.File]::Delete("$temp.bak")
        }else{[IO.File]::Move($temp,$activeFile)}
    }
    $script:step='尚未收到 R@Target@ 生效回执，请检查原开服窗口和公网版本，可再次运行 Apply.cmd 核对'
    $watch=[Diagnostics.Stopwatch]::StartNew()
    do{
        if((Read-Version $appliedFile) -eq [int]'@Target@'){
            Write-Host '服务器已确认双端 R@Target@ 在线生效。请在开发机运行 Check.cmd 核对公网版本。'
            return
        }
        Start-Sleep -Milliseconds 250
    }while($watch.Elapsed.TotalSeconds -lt 90)
    throw 'ack timeout'
}
# action（string）为中断的切换方向。返回 void，根据同盘目录移动的进度把本次切换前的原件完整移回。
function Undo-Transition([string]$action) {
    if($action -ceq 'Apply'){$save=$backup;$incoming=$stage;$digest=$prior}
    elseif($action -ceq 'Rollback'){$save=$stage;$incoming=$backup;$digest=$next}
    else{throw 'journal'}
    if([IO.File]::Exists("$save\Delivery.json")){
        Assert-Sum "$save\Delivery.json" $digest
        if([IO.File]::Exists("$state\Delivery.json")){[IO.File]::Move("$state\Delivery.json","$incoming\Delivery.json")}
        if([IO.Directory]::Exists("$save\Content")){
            if([IO.Directory]::Exists("$state\Content")){[IO.Directory]::Move("$state\Content","$incoming\Content")}
            [IO.Directory]::Move("$save\Content","$state\Content")
        }
        [IO.File]::Move("$save\Delivery.json","$state\Delivery.json")
    }
    Assert-Sum "$state\Delivery.json" $digest
    [IO.File]::Delete($journal)
}
try {
    $step='检查增量目录及切换锁'
    foreach($path in $PSScriptRoot,$new,$backup,$stage,$journal,"$state\Hotfix.lock","$state\Delivery.json"){Assert-LocalPath $path}
    $writer=[IO.File]::Open("$state\Hotfix.lock",'OpenOrCreate','ReadWrite','None')
    if('@OnlineOnly@' -ceq 'True' -or [IO.File]::Exists($appliedFile) -or [IO.File]::Exists($activeFile)){
        Publish-Online
        exit 0
    }
    if($Mode -eq 'Preflight'){
        if([IO.File]::Exists($journal)){throw 'offline recovery required'}
        $step='核对 R@Previous@、R@Target@ 回执，校验并暂存增量文件'
        New-Stage $true
        Write-Host '增量预检完成，正式资源未切换。确认无人战斗、正常停服并备份后运行 Apply.cmd 完成验签与切换。'
        exit 0
    }
    $step='请确认未在运行服务，保留当前窗口并先在原启动窗口正常停止游戏和数据库'
    foreach($path in "$state\Content","$backup\Content","$stage\Content","$backup\Delivery.json","$stage\Delivery.json","$state\Run.lock","$state\Instance.txt","$state\Data\auto.cnf"){Assert-LocalPath $path}
    if(![IO.File]::Exists("$state\Instance.txt") -or ![IO.File]::Exists("$state\Data\auto.cnf")){throw 'no existing instance'}
    $gate=[IO.File]::Open("$state\Run.lock",'Open','ReadWrite','None')
    foreach($p in [Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners()){
        if($p.Port -in @(7728,7729,13384)){throw 'busy'}
    }
    if([IO.File]::Exists($journal)){
        $step='恢复上次未完成的切换'
        $note=[IO.File]::ReadAllLines($journal)
        if($note.Length -ne 3 -or $note[1] -cne $prior -or $note[2] -cne $next){
            $step='检测到另一批次切换中断，请先使用该批次原脚本恢复'
            throw 'journal mismatch'
        }
        Undo-Transition $note[0]
        Write-Host '已恢复上次切换前的状态，请核对后再运行。'
        exit 1
    }
    $step='检查既有 服务器程序'
    Assert-Program $new '@ProgramHash@'
    & "$new\StageHost.exe" --check-live *> $null
    if($LASTEXITCODE){throw 'host check'}
    if($Mode -eq 'Apply'){$incoming=$stage;$save=$backup;$active=$prior;$wanted=$next}
    else{$incoming=$backup;$save=$stage;$active=$next;$wanted=$prior}
    $step='核对当前交付回执和双端全量签名资源'
    Write-Host '正在完整校验现有资源，请等待。'
    Assert-Delivery $state $active
    if([IO.Directory]::Exists("$save\Content") -or [IO.File]::Exists("$save\Delivery.json")){throw 'prior backup'}
    $step='核验待切换目录，需要完整传输包及足够空间'
    if($Mode -eq 'Apply'){New-Stage $false}
    Write-Host '正在完整校验待切换资源，请等待。'
    Assert-Delivery $incoming $wanted
    $step='同盘切换或自动恢复资源，意外中断后请重新运行'
    [void][IO.Directory]::CreateDirectory($save)
    $note="$state\Hotfix-$([guid]::NewGuid().ToString('N')).tmp"
    [IO.File]::WriteAllLines($note,[string[]]@($Mode,$prior,$next),$utf)
    [IO.File]::Move($note,$journal)
    try {
        [IO.File]::Move("$state\Delivery.json","$save\Delivery.json")
        [IO.Directory]::Move("$state\Content","$save\Content")
        [IO.Directory]::Move("$incoming\Content","$state\Content")
        # after-content
        [IO.File]::Move("$incoming\Delivery.json","$state\Delivery.json")
        Assert-Sum "$state\Delivery.json" $wanted
        [IO.File]::Delete($journal)
    } catch {
        $step='恢复切换前的资源。若未成功请勿开服，先重新运行相同脚本'
        Undo-Transition $Mode
        $step='已恢复切换前的状态'
        Write-Host '切换中断，已经恢复原资源。'
        throw
    }
    Write-Host "切换完成，准备使用桌面 @HostFolder@\Start.cmd 开服。请保留本窗口。"
}catch{
    Write-Host "没有启动或终止服务。失败阶段：$step。错误类型 $($_.Exception.GetType().Name)，脚本行号 $($_.InvocationInfo.ScriptLineNumber)。"
    exit 1
}finally{if($gate){$gate.Dispose()};if($writer){$writer.Dispose()}}

# 预检和错误分支均已退出。仅在成功切换且已释放两个锁后运行原有的交互启动入口。
try{
    Assert-Program $new '@ProgramHash@'
    & "$new\Start.cmd"
    if($LASTEXITCODE){throw 'start'}
}catch{
    Write-Host '资源已切换，服务启动失败或异常退出。请检查开服提示和进程状态。可使用原 Start.cmd 重试或停服后回退。'
    exit 1
}
