#requires -Version 7.4
# Package 指定预演包目录，CampaignFile 为可选活动配置。VersionOnly 只核对编译后的启动器，无需数据库或完整包。
# 返回测试摘要，失败时抛出异常。
param([Parameter(Mandatory)][string]$Package, [string]$CampaignFile, [switch]$VersionOnly)
$ErrorActionPreference='Stop'
$root=(Resolve-Path -LiteralPath $Package).Path
$expectedMinimum='0.4.3'

# 参数 Path 为启动器 DLL 的完整路径，返回最低客户端版本字符串。仅读取托管元数据，不加载或执行启动器。
function Read-StageMinimumVersion([string]$Path) {
    $stream=[IO.File]::OpenRead($Path)
    try {
        $pe=[System.Reflection.PortableExecutable.PEReader]::new($stream)
        try {
            $metadata=[System.Reflection.Metadata.PEReaderExtensions]::GetMetadataReader($pe)
            foreach ($handle in $metadata.FieldDefinitions) {
                $field=$metadata.GetFieldDefinition($handle)
                if ($metadata.GetString($field.Name) -cne 'MinimumPlayer') { continue }
                $type=$metadata.GetTypeDefinition($field.GetDeclaringType())
                if ($metadata.GetString($type.Namespace) -cne 'AstralOath.Ops' -or
                    $metadata.GetString($type.Name) -cne 'Program') { continue }
                $constant=$metadata.GetConstant($field.GetDefaultValue())
                if ($constant.TypeCode -ne [System.Reflection.Metadata.ConstantTypeCode]::String) { break }
                return [Text.Encoding]::Unicode.GetString($metadata.GetBlobBytes($constant.Value))
            }
            throw '启动器没有可核验的最低客户端版本。'
        } finally { $pe.Dispose() }
    } finally { $stream.Dispose() }
}

$minimum=Read-StageMinimumVersion (Join-Path $root 'StageHost.dll')
if ($minimum -cne $expectedMinimum) { throw "最低客户端版本应为 $expectedMinimum，启动器实际为 $minimum。" }
if ($VersionOnly) {
    Write-Output "已确认启动器最低客户端版本为 $minimum。未启动服务。"
    return
}

$exe=Join-Path $root 'StageHost.exe'
$state=Join-Path $root 'StageState'
if (!(Test-Path $exe -PathType Leaf)) {throw '缺少随包启动入口 StageHost.exe'}
if (Test-Path $state) { throw '只允许在从未初始化的测试包上执行' }
$source=Join-Path $PSScriptRoot '../../Server/Host'
$migrations=@(Get-ChildItem -LiteralPath "$source/Foundation/Migrations" -File -Filter '*.sql').Count
$banners=(Get-Content -LiteralPath "$source/Summon/SummonBanners.json" -Raw | ConvertFrom-Json).banners.Count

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
$passes = if ($CampaignFile) { 4 } else { 2 }
$pending = Join-Path $state 'Campaigns.Pending'
$drafts = Join-Path $state 'Campaigns.Fresh.json'
foreach($pass in 1..$passes) {
    if ($CampaignFile -and $pass -eq 2) {
        # 在空库中模拟首次初始化后中断。错误哈希不得留下一项新活动，修正后同一实例可重试。
        [IO.File]::WriteAllText($pending,$uuid)
        [IO.File]::WriteAllText($drafts,'[]')
        & $exe --verify @values
        if ($LASTEXITCODE -eq 0) {throw '未拒绝非白名单活动配置'}
        $failed=Get-Content -LiteralPath "$state/Receipt.json" -Raw | ConvertFrom-Json
        if (!$failed.Stopped -or $failed.Passed -or $failed.Campaigns -ne 2 -or !(Test-Path -LiteralPath $pending)) {
            throw '活动验证失败后未保留原始空库进度'
        }
        Copy-Item -LiteralPath $CampaignFile -Destination $drafts -Force
    }
    if ($CampaignFile -and $pass -eq 3) {
        # 所有保存成功，但完成标记尚未落盘时重试，不能再次保存或修改版本。
        [IO.File]::WriteAllText($pending,$uuid)
    }
    $expectedCampaigns = if ($CampaignFile -and $pass -gt 1) { 7 } else { 2 }
    & $exe --verify @values
    if($LASTEXITCODE -ne 0){throw "第 $pass 次预演失败"}
    $report=Get-Content -LiteralPath "$state/Receipt.json" -Raw | ConvertFrom-Json
    if (!$report.Passed -or !$report.Stopped -or $report.Migrations -ne $migrations -or
        $report.Banners -ne $banners -or $report.Campaigns -ne $expectedCampaigns -or $report.Players -ne 0 -or $report.Accounts -ne 0 -or
        !$report.UnknownLoginRejected -or
        !$report.AdminLogin -or $report.Database -notlike '8.4.*' -or $report.MinimumVersion -cne $expectedMinimum) {throw '服务、管理页或独立库检查未通过'}
    if ($CampaignFile -and $pass -gt 1 -and ((Test-Path -LiteralPath $pending) -or
        $report.CampaignsAdded -ne $(if ($pass -eq 2) { 5 } else { 0 }))) { throw '活动没有按预期幂等完成' }
    $fingerprint=(Get-FileHash "$state/Access.txt").Hash
    if ($pass -eq 1){$initial=$fingerprint;$uuid=$report.Instance}
    elseif (!$uuid -or $uuid -ne $report.Instance -or $fingerprint -ne $initial){throw '重复启动未保留数据库或管理登录信息'}
    $active=[Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners()
    if (@($active|Where-Object {$_.Port -in $values}).Count) { throw '预演后端口仍在监听' }
}
'预演目录校验、端口冲突、配置隔离、空库迁移、未注册账号拒绝、后台登录、复用启动和正常停机均通过'
