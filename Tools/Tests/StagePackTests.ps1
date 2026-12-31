#requires -Version 7.4
# 以真实依赖和服务发布物验证打包。RuntimeRoot、ServerRoot、CrtRoot 为 string 输入目录。
# LiveIp 为可选 string 公网 IPv4，指定时额外验证正式包与预演包的内容差异。
# 输出 string 验收摘要。测试使用占位启动程序，不启动服务，失败抛出异常。
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$RuntimeRoot,
    [Parameter(Mandatory)][string]$ServerRoot,
    [Parameter(Mandatory)][string]$CrtRoot,
    [string]$LiveIp
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$pack = Join-Path $project 'Server/Ops/StagePack.ps1'
$work = Join-Path $project ('.artifacts/ShipPrep/PackTest/Run' + [Guid]::NewGuid().ToString('N'))
$fixture = [IO.Directory]::CreateDirectory("$work/Host").FullName
$arguments = @{
    RuntimeRoot = $RuntimeRoot
    ServerRoot = $ServerRoot
    CrtRoot = $CrtRoot
    HostRoot = $fixture
    Output = "$work/Package"
}

# 断言预检失败且没有残留包。Inputs 为 hashtable 打包实参，Reason 为 string 预期错误片段。
# 输出 void，失败原因不匹配或出现残留时抛出异常。
function Assert-StageRejection([hashtable]$Inputs, [string]$Reason) {
    try { & $pack @Inputs } catch {
        if (!$_.Exception.Message.Contains($Reason)) { throw }
        if (Test-Path -LiteralPath $Inputs.Output) { throw '预检失败后出现了输出目录' }
        return
    }
    throw "未拦截错误 $Reason"
}

foreach ($file in 'StageHost.exe','StageHost.dll','StageHost.deps.json','StageHost.runtimeconfig.json',
                   'StageHost.pdb','Access.txt','appsettings.Production.json','server.pfx','Extra.dll') {
    [IO.File]::WriteAllText("$fixture/$file", 'test')
}
Assert-StageRejection $arguments 'MySqlConnector.dll'
Copy-Item -LiteralPath "$ServerRoot/Game/MySqlConnector.dll" -Destination $fixture
Set-Content -LiteralPath "$fixture/StageHost.dll" -Stream 'TestPrivate' -Value 'not for deployment'
$bad = $arguments.Clone()
$bad.HostRoot = "$work/Alias"
New-Item -Path $bad.HostRoot -ItemType Junction -Target $fixture | Out-Null
try { Assert-StageRejection $bad '重解析点' } finally { Remove-Item -LiteralPath $bad.HostRoot }

$bad = $arguments.Clone()
$bad.RuntimeRoot = [IO.Directory]::CreateDirectory("$work/Modified").FullName
[IO.Directory]::CreateDirectory("$work/Modified/MySql") | Out-Null
[IO.File]::WriteAllText("$work/Modified/MySql/LICENSE", 'damaged')
Copy-Item -LiteralPath "$RuntimeRoot/Dependencies.sha256" -Destination $bad.RuntimeRoot
Assert-StageRejection $bad 'MySql/LICENSE'
Add-Content -LiteralPath "$work/Modified/Dependencies.sha256" -Value (('0' * 64) + '  Runtime/../Access.txt')
Assert-StageRejection $bad 'Dependencies.sha256'

if ($PSBoundParameters.ContainsKey('LiveIp')) {
    $bad = $arguments.Clone()
    foreach ($invalid in '', 'localhost', '::1', '::ffff:127.0.0.1', '127.1', '0.0.0.0', '127.0.0.1',
                      '10.0.0.1', '100.64.0.1', '169.254.2.1', '172.31.0.1', '192.168.1.2', '192.0.2.1',
                      '198.18.0.1', '198.51.100.1', '203.0.113.1', '224.0.0.1', '255.255.255.255',
                      " $LiveIp", "${LiveIp}:80", "$LiveIp`r`n$LiveIp", "$LiveIp & echo test") {
        $bad.LiveIp = $invalid
        Assert-StageRejection $bad 'IPv4'
    }
    $bad.LiveIp = $LiveIp
    $bad.ServerRoot = "$work/Modified"
    $acme = [IO.Directory]::CreateDirectory("$work/Modified/Game/Acme").FullName
    foreach ($name in 'lego.exe','LICENSE') {
        Assert-StageRejection $bad "Game/Acme/$name"
        [IO.File]::WriteAllText("$acme/$name", 'tampered')
        Assert-StageRejection $bad "摘要不匹配 Game/Acme/$name"
        Copy-Item -LiteralPath "$ServerRoot/Game/Acme/$name" -Destination "$acme/$name" -Force
    }
}

& $pack @arguments
$destination = $arguments.Output
$entries = Get-Content -LiteralPath "$destination/Files.sha256"
$files = Get-ChildItem -LiteralPath $destination -File -Recurse -Force
if ($entries.Count -ne 462 -or $files.Count -ne 463) { throw '包中文件总数不匹配' }
if (Get-Item -LiteralPath "$destination/StageHost.dll" -Stream 'TestPrivate' -ErrorAction SilentlyContinue) {
    throw '打包携带了 NTFS 附加数据流'
}
$seen = @{}
foreach ($line in $entries) {
    if ($line -cnotmatch '^([a-f0-9]{64})  ([A-Za-z0-9_./-]+)$') { throw '摘要格式不符' }
    $path = $Matches[2]
    if ($seen.ContainsKey($path) -or $Matches[1] -ne (Get-FileHash -LiteralPath "$destination/$path").Hash) {
        throw "清单重复或摘要不符 $path"
    }
    $seen[$path] = $true
}
foreach ($path in 'Access.txt','appsettings.Production.json','server.pfx','StageHost.pdb','Extra.dll','Files.sha256','GoldMakeup.ps1','GoldMakeup.cmd') {
    if ($seen.ContainsKey($path)) { throw "不应收录 $path" }
}
foreach ($path in 'Admin/wwwroot/Index.html','Admin/wwwroot/Panel.js.br','Admin/wwwroot/Banner.css.gz',
                   'Game/AstralOath.Server.dll','StageHost.exe','MySql/bin/msvcp140.dll','MySql/bin/vcruntime140_1.dll') {
    if (!$seen.ContainsKey($path)) { throw "漏打包 $path" }
}
if ($PSBoundParameters.ContainsKey('LiveIp')) {
    $live = $arguments.Clone()
    $live.Output = "$work/Live"
    $live.LiveIp = $LiveIp
    & $pack @live
    $root = $live.Output
    $liveEntries = Get-Content -LiteralPath "$root/Files.sha256"
    if ($liveEntries.Count -ne 468 -or @(Get-ChildItem -LiteralPath $root -File -Recurse -Force).Count -ne 469) {
        throw '正式包文件数量不符'
    }
    $expected = @($entries)
    foreach ($name in 'PublicIp.txt','Start.cmd','Game/Acme/lego.exe','Game/Acme/LICENSE') {
        $hash = (Get-FileHash -LiteralPath "$root/$name").Hash.ToLowerInvariant()
        $expected += "$hash  $name"
    }
    foreach ($name in 'GoldMakeup.ps1','GoldMakeup.cmd') {
        $hash = (Get-FileHash -LiteralPath "$project/Server/Ops/$name").Hash.ToLowerInvariant()
        if ((Get-FileHash -LiteralPath "$root/$name").Hash -ine $hash) { throw "补偿入口不匹配 $name" }
        $expected += "$hash  $name"
    }
    if (Compare-Object $expected $liveEntries -CaseSensitive) { throw '正式包与预演包存在额外差异' }
    if ([Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes("$root/PublicIp.txt")) -cne $LiveIp) {
        throw '正式地址不是单个规范 IPv4'
    }
    $cmd = [Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes("$root/Start.cmd"))
    $expectedCmd = '@echo off','setlocal DisableDelayedExpansion','"%~dp0StageHost.exe" --live','if errorlevel 1 pause',''
    if ($cmd -cne ($expectedCmd -join "`r`n")) { throw '正式入口的路径定位、启动参数或错误停留行为不符' }
    '正式包通过，468 份文件摘要、地址格式、启动入口、工具完整性与预演包差异已检查。'
}
try { & $pack @arguments } catch {
    if (!$_.Exception.Message.Contains('已存在')) { throw }
    '预演打包通过，462 份文件摘要、缺件、重解析点、依赖损坏、清单篡改、附加数据流、白名单和防覆盖均已检查。'
    return
}
throw '允许覆盖已有输出'
