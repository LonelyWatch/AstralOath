#requires -Version 7.4
# Package（string）为真实正式包，Work（string）为新隔离目录。输出 string 测试记录，不启动正式服务，不读取注册凭据。
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Package, [Parameter(Mandatory)][string]$Work)
$ErrorActionPreference = 'Stop'
$Work = [IO.Path]::GetFullPath($Work)
if (Test-Path -LiteralPath $Work) { throw '请使用新的验收目录' }
$sample = Join-Path $Work 'Sample'
$null = New-Item -ItemType Directory -Path $sample
$exe = Join-Path (Resolve-Path -LiteralPath $Package).Path 'StageHost.exe'
$archive = [guid]::NewGuid().ToString('N')
$utf8 = [Text.UTF8Encoding]::new($false)
$key = [Security.Cryptography.RSA]::Create(2048)
$pub = $key.ExportParameters($false)
$trust = Join-Path $Work 'Public.json'
@{modulus=[Convert]::ToBase64String($pub.Modulus);exponent=[Convert]::ToBase64String($pub.Exponent)} |
    ConvertTo-Json -Compress | Set-Content -LiteralPath $trust -Encoding utf8NoBOM

# platform（string）为平台目录，id（string）为归档编号。返回 void，以临时签名写入最小测试清单。
function Write-TestContent([string]$platform, [string]$id) {
    $base = Join-Path $sample "Content/$platform"
    $null = [IO.Directory]::CreateDirectory("$base/yooasset/Foundation")
    $native = if ($platform -eq 'Windows') {'StandaloneWindows64'} else {'Android'}
    $identity = @{archiveId=$id;platform=$native;baselineId=[guid]::NewGuid().ToString('N');packageVersion='foundation-82'}
    [IO.File]::WriteAllText("$base/ReplayIdentity.json", ($identity|ConvertTo-Json -Compress), $utf8)
    [IO.File]::WriteAllText("$base/yooasset/Foundation/test.bundle", 'data', $utf8)
    $files = foreach ($name in 'ReplayIdentity.json','yooasset/Foundation/test.bundle') {
        $file = Get-Item -LiteralPath "$base/$name"
        @{path=$name;size=$file.Length;sha256=(Get-FileHash $file.FullName).Hash.ToLowerInvariant()}
    }
    $bytes = $utf8.GetBytes((@{version=82;schemaVersion=3;protocolVersion=1;files=$files}|ConvertTo-Json -Depth 5 -Compress))
    [IO.File]::WriteAllBytes("$base/manifest.json", $bytes)
    [IO.File]::WriteAllBytes("$base/manifest.sig", $key.SignData($bytes,'SHA256',[Security.Cryptography.RSASignaturePadding]::Pkcs1))
}

# allow（bool）为是否期望放行，label（string）是用例名。返回 void，检查只读命令的退出状态。
function Test-DeliveryResult([bool]$allow,[string]$label) {
    $start = [Diagnostics.ProcessStartInfo]::new($exe)
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardInput = $true
    $start.RedirectStandardError = $true
    $start.RedirectStandardOutput = $true
    foreach ($part in '--check-delivery',$sample,$trust) { $start.ArgumentList.Add($part) }
    $process = [Diagnostics.Process]::Start($start)
    try {
        $process.StandardInput.Close()
        if (!$process.WaitForExit(30000)) { $process.Kill($true); throw "超时 $label" }
        if (($process.ExitCode -eq 0) -ne $allow) { throw "检查结果错误 $label" }
        Write-Output "通过 $label"
    } finally { $process.Dispose() }
}

try {
    @{formatVersion=1;contentVersion=82;archiveId=$archive;fileCount=8} | ConvertTo-Json | Set-Content "$sample/Delivery.json"
    Write-TestContent Windows $archive
    Test-DeliveryResult $false '单端资源'
    Write-TestContent AndroidEtc2 $archive
    Test-DeliveryResult $true '同批双端签名'
    [IO.File]::WriteAllText("$sample/Content/Windows/yooasset/Foundation/test.bundle", 'fake', $utf8)
    Test-DeliveryResult $false '同长度资源被替换'
    Write-TestContent Windows $archive
    Write-TestContent AndroidEtc2 ([guid]::NewGuid().ToString('N'))
    Test-DeliveryResult $false '不同归档'
    Write-TestContent AndroidEtc2 $archive
    [IO.File]::Copy("$sample/Content/Windows/manifest.sig","$sample/Content/AndroidEtc2/manifest.sig",$true)
    Test-DeliveryResult $false '签名错配'
    Write-TestContent AndroidEtc2 $archive
    Test-DeliveryResult $true '修复后重新检查'
} finally { $key.Dispose() }
