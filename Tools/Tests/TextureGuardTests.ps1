#requires -Version 7.4
# 默认用小型本机清单检查选择、校验和失败行为。-VerifyR83R84 额外核验保留的真实事故包。
[CmdletBinding()]
param([switch]$VerifyR83R84,[string]$AlignedBundle)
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

# 可选实包由 AlignBundles.py 生成，必须包含 Texture2D。两份清单使用不同文件名以确保两边都读取内容。
if($AlignedBundle){
    $source=Get-Item -LiteralPath $AlignedBundle
    if ($source.PSIsContainer -or $source.Extension -cne '.bundle' -or $source.Length -le 0) {throw '需要一个有效的变长块资源包。'}
    $hash=(Get-FileHash -LiteralPath $source.FullName -Algorithm SHA256).Hash
    foreach ($side in @(@{dir=$prior;v=1},@{dir=$next;v=2})){
        $file="yooasset/Foundation/$(([string]$side.v)*32).bundle"
        $copy=[IO.Path]::GetFullPath("$($side.dir)/$file")
        [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($copy))
        [IO.File]::Copy($source.FullName,$copy)
        Write-TestManifest $side.dir $side.v $hash $file $source.Length
    }
    $row.sha256=(Get-FileHash -LiteralPath "$prior/manifest.json").Hash.ToLowerInvariant()
    $read=& $guard -Previous $previous -Batch $batch -Artifacts $art 6>&1
    if (($read -join ' ') -notmatch '共 [1-9][0-9]* 张纹理'){throw '未实际解析变长块中的纹理。'}
    Write-Output "$read"
    # 指纹不符仍需阻断，防止变长分支只按路径放行。
    Write-TestManifest $next 2 ('3'*64) $file $source.Length
    Assert-GuardFailure '签名清单不符' { & $guard -Previous $previous -Batch $batch -Artifacts $art }
}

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
