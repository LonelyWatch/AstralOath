#requires -Version 7.4
# 默认用小型本机清单检查选择、校验和失败行为。-VerifyR83R84 额外核验保留的真实事故包。
[CmdletBinding()]
param([switch]$VerifyR83R84)
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
$repo=[IO.Path]::GetFullPath("$PSScriptRoot/../..")
. "$repo/Tools/ProjectEnvironment.ps1"
Initialize-AstralProjectEnvironment -RepositoryRoot $repo | Out-Null
$guard="$repo/Tools/Hotfix/TextureGuard.ps1"
$art="$repo/.artifacts/TextureGuardTests/$([guid]::NewGuid().ToString('N'))"
$prior="$art/Hotfix/Verify/$([guid]::NewGuid().ToString('N'))/Content/AndroidEtc2"
$next="$art/Releases/Android-ETC2-v2-$([guid]::NewGuid().ToString('N'))"
$bundle="yooasset/Foundation/$('1'*32).bundle"

function Assert-GuardFailure([string]$pattern,[scriptblock]$run) {
    try { & $run }
    catch { if($_.Exception.Message -match $pattern){return};throw }
    throw "应被拒绝 $pattern"
}

function Write-TestManifest([string]$dir,[int]$version,[string]$sha,[string]$path=$bundle,[long]$size=12){
    [void][IO.Directory]::CreateDirectory($dir)
    $doc=@{version=$version;schemaVersion=3;files=@(@{path=$path;sha256=$sha;size=$size})}
    [IO.File]::WriteAllText("$dir/manifest.json",($doc|ConvertTo-Json -Depth 5))
}
# 已验签前版只保留 Verify 硬链接，主目录有同版本的错误批次。
Write-TestManifest $prior 1 ('1'*64)
Write-TestManifest "$art/Releases/Android-ETC2-v1-$([guid]::NewGuid().ToString('N'))" 1 ('3'*64)
Write-TestManifest $next 2 ('1'*64)
$row=@{path='AndroidEtc2/manifest.json';sha256=(Get-FileHash -LiteralPath "$prior/manifest.json").Hash.ToLowerInvariant()}
$previous=@{contentVersion=1;files=@($row)}
$batch=@{targets=@(@{variant='Android-ETC2';release=$next;contentVersion=2})}
& $guard -Previous $previous -Batch $batch -Artifacts $art
$row.sha256='2'*64
Assert-GuardFailure '找不到' { & $guard -Previous $previous -Batch $batch -Artifacts $art }
$row.sha256=(Get-FileHash -LiteralPath "$prior/manifest.json").Hash.ToLowerInvariant()
Write-TestManifest $next 2 ('2'*64)
Assert-GuardFailure '纹理检查失败' { & $guard -Previous $previous -Batch $batch -Artifacts $art }

if($VerifyR83R84){
    $a=Get-Content "$repo/.artifacts/Hotfix/History/R83/Delivery.json" -Raw|ConvertFrom-Json
    $b=Get-Content "$repo/.artifacts/Hotfix/History/R84/Delivery.json" -Raw|ConvertFrom-Json
    # 原始装备图集重打后文件哈希变化，纹理仍是 ETC2_RGBA8，可以正常发布。
    foreach($item in @(
        @{dir=$prior;version=83;hash='dc76bd4739e5356db6928a240a103f9e'},
        @{dir=$next;version=84;hash='1fdae3979edfe2fd4687bed671f61ac5'}
    )){
        $path="yooasset/Foundation/$($item.hash).bundle"
        $source=Get-Item "$repo/.artifacts/Releases/Android-ETC2-v$($item.version)-*/$path"
        $file="$($item.dir)/$path"
        [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($file))
        [IO.File]::Copy($source.FullName,$file)
        Write-TestManifest $item.dir ($item.version-82) (Get-FileHash -LiteralPath $file).Hash $path $source.Length
    }
    $row.sha256=(Get-FileHash -LiteralPath "$prior/manifest.json").Hash.ToLowerInvariant()
    & $guard -Previous $previous -Batch $batch -Artifacts $art
    $batch.targets[0].release=(Get-Item "$repo/.artifacts/Releases/Android-ETC2-v84-*").FullName
    $batch.targets[0].contentVersion=84
    & $guard -Previous $b -Batch $batch
    Assert-GuardFailure '51 .*7 .*113042225' { & $guard -Previous $a -Batch $batch }
    'R84 同版本通过，R83 到 R84 拦截 51 处纹理格式变化。'
}
'Android 纹理检查测试通过。'
