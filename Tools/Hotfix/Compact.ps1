#requires -Version 7.4
# 在验签完成后将字节一致的本次产物改为同卷硬链接，所有版本目录仍须保持只读。
# Release（string）为新签名目录，SignLog（string）为该平台签名日志，BaselineContent（string）为已验签母包资源目录。
# BuildOutput（可选 string）为本次本地热更构建目录。返回 string 处理统计，不删除发布资源。
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Release,
    [Parameter(Mandatory)][string]$SignLog,
    [Parameter(Mandatory)][string]$BaselineContent,
    [string]$BuildOutput
)
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
$art=[IO.Path]::GetFullPath("$PSScriptRoot\..\..\.artifacts")

# path（string）为现有本机路径。返回 string 绝对路径，拒绝跨卷、重解析点和替代数据流。
function Resolve-LocalArtifact([string]$path){
    $full=[IO.Path]::GetFullPath($path,(Get-Location).Path).TrimEnd('\')
    if($full -notmatch '\A[A-Za-z]:\\[^:]+\z' -or [IO.Path]::GetPathRoot($full) -ine [IO.Path]::GetPathRoot($art)){throw '去重要求同一块本机磁盘'}
    for($p=$full;$p;$p=[IO.Path]::GetDirectoryName($p)){
        if([IO.File]::GetAttributes($p) -band [IO.FileAttributes]::ReparsePoint){throw '禁止通过链接目录共享文件'}
    }
    return $full
}
# path（string）为文件名，row（PSCustomObject）为已验签清单的条目。返回 void，核对大小及内容。
function Assert-Identical([string]$path,$row){
    $file=[IO.FileInfo]::new($path)
    if(($file.Attributes -band [IO.FileAttributes]::ReparsePoint) -or $file.Length -ne $row.size){throw "文件类型或大小不符 $path"}
    $stream=[IO.File]::OpenRead($path)
    try{$digest=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream))}
    finally{$stream.Dispose()}
    if($digest -ine $row.sha256){throw "文件摘要不符 $path"}
}
# root（string）为已验签的同平台目录。返回 PSCustomObject，包含资源版本以及经路径检查的 bundle 条目。
function Read-BundleIndex([string]$root){
    $manifest=[IO.File]::ReadAllText((Resolve-LocalArtifact "$root\manifest.json"))|ConvertFrom-Json
    if($manifest.schemaVersion -ne 3 -or $manifest.version -lt 1){throw '不支持的资源清单'}
    $identityPath=Resolve-LocalArtifact "$root\ReplayIdentity.json"
    $identityRows=@($manifest.files|Where-Object path -CEQ 'ReplayIdentity.json')
    if($identityRows.Count -ne 1){throw '缺少唯一的回放身份'}
    Assert-Identical $identityPath $identityRows[0]
    $identity=[IO.File]::ReadAllText($identityPath)|ConvertFrom-Json
    if($identity.platform -cne $platform -or $identity.baselineId -cnotmatch '\A[a-f0-9]{32}\z' -or
       $identity.packageVersion -cne "foundation-$($manifest.version)"){throw '平台或资源版本不匹配'}
    $rows=@{}
    foreach($row in $manifest.files){
        if($row.path -notlike '*.bundle'){continue}
        if($row.path -cnotmatch '\Ayooasset/Foundation/([a-f0-9]{32}\.bundle)\z'){throw '不支持的资源路径'}
        $name=$Matches[1]
        if($rows.ContainsKey($name) -or $row.sha256 -cnotmatch '\A[0-9a-f]{64}\z' -or $row.size -lt 1){throw '无效的资源记录'}
        $rows[$name]=$row
    }
    if(!$rows.Count){throw '资源清单为空'}
    return [pscustomobject]@{version=$manifest.version;baseline=$identity.baselineId;rows=$rows;dir=(Resolve-LocalArtifact "$root\yooasset\Foundation")}
}

$Release=Resolve-LocalArtifact $Release
$SignLog=Resolve-LocalArtifact $SignLog
$BaselineContent=Resolve-LocalArtifact $BaselineContent
if([IO.Path]::GetDirectoryName($Release) -ine "$art\Releases" -or
   [IO.Path]::GetFileName($Release) -cnotmatch '\A(Win64|Android-ETC2|Android-ASTC)-v([1-9][0-9]*)-[a-f0-9]{32}\z'){throw '非本机打包工具生成的签名目录'}
$variant=$Matches[1]
$version=[long]$Matches[2]
$platform=if($variant -eq 'Win64'){'StandaloneWindows64'}else{'Android'}
$run=[IO.Path]::GetDirectoryName($SignLog)
if([IO.Path]::GetDirectoryName($run) -ine "$art\QuickPackage" -or [IO.Path]::GetFileName($run) -cnotmatch '\ARun[a-f0-9]{32}\z' -or
   [IO.Path]::GetFileName($SignLog) -cne ($variant+'Sign.log')){throw '签名日志目录或平台错误'}
$log=[IO.File]::ReadAllLines($SignLog)
$verify=Resolve-LocalArtifact "$run\$($variant)Verify.log"
$origin=@($log -clike 'Unity build provenance: *')
if($origin.Count -ne 1 -or $log -inotcontains "Signed release $version at $Release" -or
   [IO.File]::ReadAllLines($verify) -cnotcontains "Verified release $version"){throw '找不到本次签名及验签成功记录'}
$provenance=Resolve-LocalArtifact $origin[0].Substring('Unity build provenance: '.Length).Trim()
$scratch=[IO.Path]::GetDirectoryName($provenance)
if([IO.Path]::GetFileName($provenance) -cne 'provenance.json' -or [IO.Path]::GetDirectoryName($scratch) -ine $art -or
   [IO.Path]::GetFileName($scratch) -cnotmatch '\Aunity-content-[a-f0-9]{32}\z'){throw '签名中间目录不匹配'}

$current=Read-BundleIndex $Release
$base=Read-BundleIndex $BaselineContent
if($current.version -ne $version -or $base.version -ge $version -or $current.baseline -cne $base.baseline){throw '母包身份或版本不匹配'}
$stage=Resolve-LocalArtifact "$scratch\payload\yooasset\Foundation"
$copies=@()
$stageCount=[IO.Directory]::GetFiles($stage,'*.bundle').Length
if($stageCount){
    if($stageCount -ne $current.rows.Count){throw '签名中间目录仅含部分资源'}
    $copies+=$stage
}
if($BuildOutput){
    $build=Resolve-LocalArtifact $BuildOutput
    if([IO.Path]::GetDirectoryName($build) -ine "$art\b\$variant" -or
        [IO.Path]::GetFileName($build) -cnotmatch "\Ahot-v$version-[a-f0-9]{32}\z"){throw '仅允许本次本机热更构建目录'}
    $receipt=[IO.File]::ReadAllText((Resolve-LocalArtifact "$build\package.complete.json"))|ConvertFrom-Json
    if($receipt.contentVersion -ne $version -or $receipt.baselineId -cne $base.baseline -or
        $receipt.packageDirectory -cne "bundles/$platform/Foundation/foundation-$version"){throw '热更构建回执不匹配'}
    $copies+=Resolve-LocalArtifact "$build\$($receipt.packageDirectory)"
}

# 先校验整批，防止半途才发现母包、签名中间文件或构建原件不一致。
$lookup=@{}
foreach($row in $base.rows.Values){$lookup[$row.sha256]=[IO.Path]::GetFullPath("$BaselineContent\$($row.path)")}
$links=[Collections.Generic.List[object]]::new()
$reused=0
foreach($name in $current.rows.Keys){
    $row=$current.rows[$name]
    $path="$($current.dir)\$name"
    Assert-Identical $path $row
    if($lookup.ContainsKey($row.sha256)){
        $original=$lookup[$row.sha256]
        Assert-Identical $original $row
        $links.Add(@{source=$original;target=$path})
        $reused++
    }
    foreach($copy in $copies){
        Assert-Identical "$copy\$name" $row
        $links.Add(@{source=$path;target="$copy\$name"})
    }
}
foreach($item in $links){
    $temporary=Join-Path ([IO.Path]::GetDirectoryName($item.target)) ([guid]::NewGuid().ToString('N')+'.link')
    New-Item -ItemType HardLink -Path $temporary -Target $item.source -ErrorAction Stop|Out-Null
    try{[IO.File]::Move($temporary,$item.target,$true)}
    finally{if([IO.File]::Exists($temporary)){[IO.File]::Delete($temporary)}}
}
Write-Output "R$version $variant 复用母包 $reused 个文件，共处理 $($links.Count) 个同卷硬链接。"
