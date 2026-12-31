#requires -Version 7.4
# 组装 Windows x64 服务包，不启动程序或申请证书。参数均为 string。
# RuntimeRoot 含依赖和清单，ServerRoot 含 Game 和 Admin，HostRoot 含启动器，
# CrtRoot 指向 x64 Microsoft.VC143.CRT，Output 为新建目录。
# LiveIp 为可选固定公网 IPv4，指定时生成正式启动入口，省略时保持原离线预演包。
# DeliveryPublicKey 为可选的正式资源公钥 JSON 路径，指定时等待双端资源和发信配置并核对签名。
# 输出 string 摘要。仅在全部文件复制和复核通过后写入 Files.sha256。
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$RuntimeRoot,
    [Parameter(Mandatory)][string]$ServerRoot,
    [Parameter(Mandatory)][string]$HostRoot,
    [Parameter(Mandatory)][string]$CrtRoot,
    [Parameter(Mandatory)][string]$Output,
    [string]$LiveIp,
    [string]$DeliveryPublicKey
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

# 逐级检查源文件或目标目录路径，禁止通过链接跳转。Path 为 string 本地路径，
# 输出 string 规范绝对路径。缺少文件和目录由调用方按用途检查。
function Resolve-StagePath([string]$Path) {
    $absolute = [IO.Path]::GetFullPath($Path, $PWD.ProviderPath)
    for ($part = $absolute; $part; $part = [IO.Path]::GetDirectoryName($part)) {
        if ([IO.Path]::Exists($part) -and ([IO.File]::GetAttributes($part) -band [IO.FileAttributes]::ReparsePoint)) {
            throw "禁止使用重解析点 $part"
        }
    }
    return $absolute
}

# 将明确允许的非空文件加入清单并记录源摘要。Root 为 string 源目录，File 为 string 相对路径，
# Target 为 string 包内路径，Expected 为 string 依赖预期摘要。输出 void，缺失、重复或损坏时抛出异常。
function Add-StageFile([string]$Root, [string]$File, [string]$Target = $File, [string]$Expected = '') {
    $path = Resolve-StagePath ([IO.Path]::Combine($Root, $File))
    if (![IO.File]::Exists($path) -or [IO.FileInfo]::new($path).Length -eq 0) { throw "缺失或为空 $File" }
    $hash = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($Expected -and $Expected -cne $hash) { throw "依赖摘要不匹配 $File" }
    $files.Add($Target, @{ Source = $path; Hash = $hash })
}

# OpsRoot 为 string，指向当前受版本控制的运维目录。返回 void，仅正式包加入固定的两件工具及摘要。
function Add-StageGoldMakeup([string]$OpsRoot) {
    foreach ($file in 'GoldMakeup.ps1','GoldMakeup.cmd') { Add-StageFile $OpsRoot $file }
}

$destination = Resolve-StagePath $Output
if ([IO.Path]::Exists($destination)) { throw "输出路径已存在 $destination" }
$files = @{}
$package = '预演包'
if ($PSBoundParameters.ContainsKey('DeliveryPublicKey') -and !$PSBoundParameters.ContainsKey('LiveIp')) {
    throw '只有正式包可启用双端交付检查'
}
if ($PSBoundParameters.ContainsKey('LiveIp')) {
    # TryParse 接受缩写或非十进制，必须与规范点分十进制表示逐字符相等。
    [Net.IPAddress]$address = $null
    if (![Net.IPAddress]::TryParse($LiveIp, [ref]$address) -or
        $address.AddressFamily -ne [Net.Sockets.AddressFamily]::InterNetwork -or
        ![string]::Equals($address.ToString(), $LiveIp, [StringComparison]::Ordinal)) {
        throw 'LiveIp 必须为单个规范公网 IPv4 地址'
    }
    # 排除私网、共享地址、保留段、文档示例、测试段和多播，不探测公网目标。
    # https://www.iana.org/assignments/iana-ipv4-special-registry/
    foreach ($block in '0.0.0.0/8','10.0.0.0/8','100.64.0.0/10','127.0.0.0/8','169.254.0.0/16',
                       '172.16.0.0/12','192.0.0.0/24','192.0.2.0/24','192.88.99.0/24','192.168.0.0/16',
                       '198.18.0.0/15','198.51.100.0/24','203.0.113.0/24','224.0.0.0/4','240.0.0.0/4') {
        if ([Net.IPNetwork]::Parse($block).Contains($address)) { throw 'LiveIp 不是可用的公网 IPv4 地址' }
    }

    # 与 Publish.ps1 固定的 go-acme/lego v5.10.3 Windows x64 文件分别核验。
    Add-StageFile $ServerRoot 'Game/Acme/lego.exe' -Expected '73029398d87a666f6a3f1632d033a6ba720ff6a540e40e5950294ed24a9c9eb9'
    Add-StageFile $ServerRoot 'Game/Acme/LICENSE' -Expected 'bf12923e71046c564f4163c00c3aa6b3581b51858f099a035f5baf2216addf6e'
    $start = '@echo off','setlocal DisableDelayedExpansion','"%~dp0StageHost.exe" --live','if errorlevel 1 pause',''
    $generated = @{ 'PublicIp.txt' = $LiveIp; 'Start.cmd' = $start -join "`r`n" }
    if ($PSBoundParameters.ContainsKey('DeliveryPublicKey')) {
        $public = Get-Content -Raw -LiteralPath (Resolve-StagePath $DeliveryPublicKey) | ConvertFrom-Json -AsHashtable
        $rsa = [Security.Cryptography.RSA]::Create()
        try {
            $rsa.ImportParameters([Security.Cryptography.RSAParameters]@{
                Modulus = [Convert]::FromBase64String($public.modulus)
                Exponent = [Convert]::FromBase64String($public.exponent)
            })
            if ($rsa.KeySize -lt 2048) { throw '无效的发行公钥' }
            $onlyPublic = $rsa.ExportParameters($false)
            $generated['DeliveryKey.json'] = @{
                modulus = [Convert]::ToBase64String($onlyPublic.Modulus)
                exponent = [Convert]::ToBase64String($onlyPublic.Exponent)
            } | ConvertTo-Json -Compress
        } finally { $rsa.Dispose() }
    }
    foreach ($name in $generated.Keys) {
        $content = [Text.Encoding]::ASCII.GetBytes($generated[$name])
        $hash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($content)).ToLowerInvariant()
        $files.Add($name, @{ Bytes = $content; Hash = $hash })
    }
    Add-StageGoldMakeup $PSScriptRoot
    $package = '正式包'
}
foreach ($file in 'StageHost.exe','StageHost.dll','StageHost.runtimeconfig.json','StageHost.deps.json','MySqlConnector.dll') {
    Add-StageFile $HostRoot $file
}
foreach ($file in 'msvcp140.dll','vcruntime140.dll','vcruntime140_1.dll') {
    Add-StageFile $CrtRoot $file "MySql/bin/$file"
}
foreach ($app in 'Game/AstralOath.Server','Admin/AstralOath.Admin') {
    foreach ($suffix in '.exe','.dll','.runtimeconfig.json','.deps.json','.staticwebassets.endpoints.json') {
        Add-StageFile $ServerRoot "$app$suffix"
    }
}
foreach ($file in 'Game/AstralOath.Battle.dll','Game/AstralOath.Shared.dll','Game/Google.Protobuf.dll',
                   'Game/MySqlConnector.dll','Admin/MySqlConnector.dll','Game/Microsoft.Extensions.Hosting.WindowsServices.dll',
                   'Game/System.ServiceProcess.ServiceController.dll','Game/runtimes/win/lib/net10.0/System.ServiceProcess.ServiceController.dll') {
    Add-StageFile $ServerRoot $file
}
foreach ($asset in 'Index.html','Panel.css','Panel.js','Banner.css','Banner.js') {
    foreach ($suffix in '','.gz','.br') { Add-StageFile $ServerRoot "Admin/wwwroot/$asset$suffix" }
}

# 本批 .NET / ASP.NET Core 10.0.14 与 MySQL 8.4.13 的 421 条已审核路径和摘要。
# 统一为 UTF-8 无 BOM、LF 分隔、末尾无换行。更换依赖时需复核文件列表后主动更新此摘要。
$manifest = Resolve-StagePath ([IO.Path]::Combine($RuntimeRoot, 'Dependencies.sha256'))
$lines = [IO.File]::ReadAllLines($manifest)
$bytes = [Text.Encoding]::UTF8.GetBytes(($lines -join [char]10))
$identity = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes))
if ($identity -cne 'D1F67535EAF49DC4FFDEA9680420EDC70FD16B3B4E8684796AF4A8922FF11954') {
    throw 'Dependencies.sha256 与审核过的依赖清单不一致'
}
foreach ($line in $lines) {
    $hash, $relative = $line -split '  ', 2
    Add-StageFile $RuntimeRoot $relative -Expected $hash
}

$names = [string[]]$files.Keys
[Array]::Sort($names, [StringComparer]::Ordinal)
$checksums = foreach ($name in $names) {
    $file = $files[$name]
    $target = [IO.Path]::Combine($destination, $name)
    [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target)) | Out-Null
    # 只写入已计算摘要的主数据流。File.Copy 还会携带不参与摘要的 NTFS 附加数据流。
    $sourceStream = if ($file.ContainsKey('Bytes')) { [IO.MemoryStream]::new($file.Bytes, $false) }
                    else { [IO.File]::OpenRead($file.Source) }
    try {
        $targetStream = [IO.File]::Open($target, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write)
        try { $sourceStream.CopyTo($targetStream) } finally { $targetStream.Dispose() }
    } finally { $sourceStream.Dispose() }
    if ((Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash -ne $file.Hash) { throw "复制后摘要不匹配 $name" }
    "$($file.Hash)  $name"
}
[IO.File]::WriteAllLines([IO.Path]::Combine($destination,'Files.sha256'), [string[]]$checksums, [Text.UTF8Encoding]::new($false))
"已校验 $($files.Count) 份文件并生成$package $destination"
