#requires -Version 7.4
# 参数 Package 为 string 类型，指定专供测试的新预演包目录。输出测试结果，失败时抛出异常。
param([Parameter(Mandatory)][string]$Package)
$ErrorActionPreference='Stop'
$root=(Resolve-Path -LiteralPath $Package).Path
$exe=Join-Path $root 'StageHost.exe'
$state=Join-Path $root 'StageState'
if (!(Test-Path $exe -PathType Leaf)) {throw '缺少随包启动入口 StageHost.exe'}
if (Test-Path $state) { throw '只允许在从未初始化的测试包上执行' }

# 为本机测试选择空闲回环端口。无参数，输出 TcpListener，调用者负责关闭。
function New-StageListener {
    $socket=[Net.Sockets.TcpListener]::new([ipaddress]::Loopback,0)
    $socket.Start()
    return $socket
}
$ports=@(New-StageListener;New-StageListener;New-StageListener)
try {
    $values=@($ports|ForEach-Object {$_.LocalEndpoint.Port})
    & $exe --check
    if ($LASTEXITCODE -ne 0 -or (Test-Path $state)) { throw '校验失败或写入了实例' }
    & $exe --verify @values
    if ($LASTEXITCODE -eq 0 -or (Test-Path $state)) {throw '端口冲突未在初始化前阻止启动'}
    $foreign=Join-Path $root 'Game/appsettings.Production.json'
    if(Test-Path $foreign){throw '测试包存在额外配置'}
    try {
        [IO.File]::WriteAllText($foreign,'{}')
        & $exe --check
        if ($LASTEXITCODE -eq 0) { throw '未拒绝额外的服务器配置' }
    } finally { Remove-Item -LiteralPath $foreign }
} finally {foreach($s in $ports){$s.Stop()}}
foreach($pass in 1,2) {
    & $exe --verify @values
    if($LASTEXITCODE -ne 0){throw "第 $pass 次预演失败"}
    $report=Get-Content -LiteralPath "$state/Receipt.json" -Raw | ConvertFrom-Json
    if (!$report.Passed -or !$report.Stopped -or $report.Migrations -ne 92 -or
        $report.Banners -ne 6 -or $report.Campaigns -ne 1 -or $report.Players -ne 0 -or
        !$report.AdminLogin -or $report.Database -notlike '8.4.*' -or $report.MinimumVersion -ne '0.4.0') {throw '服务、管理页或独立库检查未通过'}
    $fingerprint=(Get-FileHash "$state/Access.txt").Hash
    if ($pass -eq 1){$initial=$fingerprint;$uuid=$report.Instance}
    elseif (!$uuid -or $uuid -ne $report.Instance -or $fingerprint -ne $initial){throw '重复启动未保留数据库或管理登录信息'}
    $active=[Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners()
    if (@($active|Where-Object {$_.Port -in $values}).Count) { throw '预演后端口仍在监听' }
}
'预演目录校验、端口冲突、配置隔离、空库迁移、后台登录、复用启动和正常停机均通过'
