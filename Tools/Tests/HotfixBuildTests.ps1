#requires -Version 7.4
# 仅用内存响应演练双端线上版本、签名摘要、构建回执和只读检查，不请求网络或生成正式内容。
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
. "$PSScriptRoot/../Hotfix/Release.ps1"
# Label 为断言说明，Code 是预期失败的脚本块。返回 void。
function Assert-Refused([string]$Label,[scriptblock]$Code){
    try { & $Code | Out-Null } catch { return }
    throw "未拒绝 $Label"
}
$data=@{}
$files=@()
$settings=@{AppVersion='1.3.0';Development=$false;DevelopmentHttp=$false}
$left=@{appVersion='1.3.0';archiveId='a'*32;contentVersion=101;platforms=@()}
foreach($name in 'Windows','AndroidEtc2'){
    $settings[$name]=@{ManifestUrl="https://host.invalid/$name/manifest.json";SignatureUrl="https://host.invalid/$name/manifest.sig"}
    $left.platforms+=@{name=$name;baselineId=if($name -eq 'Windows'){'b'*32}else{'c'*32}}
    foreach($file in 'manifest.json','manifest.sig','ReplayIdentity.json'){
        $path="$name/$file"
        $bytes=[Text.Encoding]::UTF8.GetBytes('{"version":101,"label":"'+$path+'"}')
        $data[$path]=$bytes
        $files+=@{path=$path;size=$bytes.Length;sha256=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes)).ToLowerInvariant()}
    }
}
$left.files=$files
# 在独立作用域模拟 TLS 流提前结束、持续断连和 HTTP 拒绝，不访问公网。
& {
    $probe=@{attempt=0;mode='recover'}
    # 无显式参数，忽略请求选项。返回模拟的 HTTP 响应对象或抛出网络错误。
    function Invoke-WebRequest {
        $probe.attempt++
        if($probe.mode -eq 'denied'){throw [Net.Http.HttpRequestException]::new('denied',$null,[Net.HttpStatusCode]::Forbidden)}
        if($probe.mode -eq 'down' -or $probe.attempt -lt 3){
            throw [Net.Http.HttpRequestException]::new('disconnected',[IO.IOException]::new('unexpected EOF'))
        }
        return @{StatusCode=200;RawContentLength=2;RawContentStream=[IO.MemoryStream]::new([byte[]](12,34))}
    }
    # 无显式参数，无返回值。测试中跳过等待。
    function Start-Sleep {}
    $testUri=[Uri]'https://host.invalid/Windows/manifest.json'
    $result=Read-PublicBytes $testUri
    if($probe.attempt -ne 3 -or $result -isnot [byte[]] -or ($result -join ',') -ne '12,34'){throw '临时断连后未取到完整响应'}
    $probe.attempt=0
    $probe.mode='down'
    Assert-Refused '持续断连' { Read-PublicBytes $testUri }
    if($probe.attempt -ne 3){throw '断连重试次数超限'}
    $probe.attempt=0
    $probe.mode='denied'
    Assert-Refused '拒绝访问' { Read-PublicBytes $testUri }
    if($probe.attempt -ne 1){throw '不应重试拒绝访问'}
}
# Uri 为测试端点。返回模拟的响应字节。
function Read-PublicBytes([Uri]$Uri){ return ,$data[$Uri.AbsolutePath.TrimStart('/')] }
$sample=Get-PublicRelease $settings
Assert-PublicRelease $sample $left
$sample['Windows/manifest.sig'][0]++
Assert-Refused '签名被替换' { Assert-PublicRelease $sample $left }
$sample['Windows/manifest.sig'][0]--
$data['AndroidEtc2/manifest.json']=[Text.Encoding]::UTF8.GetBytes('{"version":102}')
Assert-Refused '双端分版' { Get-PublicRelease $settings }
$settings.Windows.ManifestUrl='http://host.invalid/Windows/manifest.json'
Assert-Refused '明文地址' { Get-PublicRelease $settings }
$plan=@{kind='Hot';appVersion='1.3.0';texture='Etc2';contentVersion=103}
$batch=@{status='Verified';kind='Hot';targets=@(
    @{variant='Win64';archiveId='a'*32;baselineId='b'*32;contentVersion=103},
    @{variant='Android-ETC2';archiveId='a'*32;baselineId='c'*32;contentVersion=103}
)}
Assert-HotfixBatch $plan $batch $left
foreach($key in 'archiveId','baselineId','variant','contentVersion'){
    $old=$batch.targets[1][$key]
    $batch.targets[1][$key]=$batch.targets[0][$key]
    if($key -eq 'archiveId'){$batch.targets[1][$key]='e'*32}
    if($key -eq 'contentVersion'){$batch.targets[1][$key]=101}
    Assert-Refused $key { Assert-HotfixBatch $plan $batch $left }
    $batch.targets[1][$key]=$old
}
$batch.status='Failed'
Assert-Refused '失败批次' { Assert-HotfixBatch $plan $batch $left }
$batch.status='Verified'
$plan.contentVersion=101
foreach($target in $batch.targets){$target.contentVersion=101}
Assert-Refused '重复版本号' { Assert-HotfixBatch $plan $batch $left }
$left.platforms[0].totalBytes=4GB
$left.platforms[1].totalBytes=5GB
if((Get-HotfixReserve $left) -lt 15GB){throw '未按较大一端估算三份临时副本'}
foreach($entry in 'Build.cmd','Check.cmd','Retry.cmd','Build.ps1'){
    if(!(Test-Path -LiteralPath "$PSScriptRoot/../Hotfix/$entry")){throw "缺少入口 $entry"}
}
'双端版本、签名、地址和批次检查通过'
