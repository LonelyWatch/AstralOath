#requires -Version 7.4
# PreviousDelivery（string）为已部署回执，ReleaseRoot（string）为双端验签后的根目录，Output（string）是全新本地目录。
# HostFolder（string）是服务器桌面启动器目录名，HostDigest（string）为该版 Files.sha256 的 SHA-256。返回 string 增量统计。
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$PreviousDelivery,
    [Parameter(Mandatory)][string]$ReleaseRoot,
    [Parameter(Mandatory)][string]$Output,
    [Parameter(Mandatory)][ValidatePattern('\A[A-Za-z0-9][A-Za-z0-9_-]{0,63}\z')][string]$HostFolder,
    [Parameter(Mandatory)][ValidatePattern('\A[0-9a-fA-F]{64}\z')][string]$HostDigest,
    [switch]$OnlineOnly
)
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
$previous=[IO.Path]::GetFullPath($PreviousDelivery,(Get-Location).Path)
$ReleaseRoot=[IO.Path]::GetFullPath($ReleaseRoot,(Get-Location).Path)
$Output=[IO.Path]::GetFullPath($Output,(Get-Location).Path).TrimEnd('\')
if($Output -notmatch '^[A-Za-z]:\\[^:]+$' -or (Test-Path -LiteralPath $Output) -or
    $Output.StartsWith($ReleaseRoot.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase)){throw '请选择资源根目录外的全新本机目录'}
for($p=[IO.Path]::GetDirectoryName($Output);$p;$p=[IO.Path]::GetDirectoryName($p)){
    if([IO.Directory]::Exists($p) -and ([IO.File]::GetAttributes($p) -band [IO.FileAttributes]::ReparsePoint)){throw '输出路径不能经过目录链接'}
}
# path（string）为已知文件绝对路径。返回 string，文件的十六进制 SHA-256，拒绝重解析点。
function Get-LocalDigest([string]$path){
    if($path -notmatch '^[A-Za-z]:\\[^:]+$'){throw '必须使用本机文件'}
    for($p=$path;$p;$p=[IO.Path]::GetDirectoryName($p)){
        if([IO.File]::GetAttributes($p) -band [IO.FileAttributes]::ReparsePoint){throw '资源路径不能经过链接'}
    }
    return (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
}
$prior=Get-LocalDigest $previous
$next=Get-LocalDigest "$ReleaseRoot\Delivery.json"
# path（string）为前次或本次交付回执。返回 PSCustomObject，拒绝错误平台、重复项及非资源路径。
function Read-HotfixReceipt([string]$path){
    if([IO.FileInfo]::new($path).Length -gt 4MB){throw '回执过大'}
    $receipt=[IO.File]::ReadAllText($path)|ConvertFrom-Json
    if($receipt.formatVersion -ne 1 -or $receipt.appVersion -cnotmatch '\A[0-9]+\.[0-9]+\.[0-9]+\z' -or
       $receipt.contentVersion -cnotmatch '\A[1-9][0-9]{0,9}\z' -or [long]$receipt.contentVersion -gt [int]::MaxValue -or
       $receipt.archiveId -cnotmatch '\A[0-9a-f]{32}\z' -or $receipt.fileCount -ne $receipt.files.Count -or
       $receipt.platforms.Count -ne 2 -or $receipt.platforms[0].baselineId -eq $receipt.platforms[1].baselineId){throw '回执身份错误'}
    foreach($name in 'Windows','AndroidEtc2'){
        $platform=@($receipt.platforms | Where-Object name -CEQ $name)
        if($platform.Count -ne 1 -or $platform[0].baselineId -cnotmatch '\A[0-9a-f]{32}\z'){throw "回执平台错误 $name"}
    }
    $paths=@{}
    foreach($row in $receipt.files){
        if($row.path -cnotmatch '\A(Windows|AndroidEtc2)/(manifest\.(json|sig)|ReplayIdentity\.json|yooasset/Foundation/[a-zA-Z0-9_-]{1,120}\.(bundle|hash|version|bytes))\z' -or
            $paths.ContainsKey($row.path) -or $row.sha256 -cnotmatch '\A[a-f0-9]{64}\z' -or $row.size -lt 0 -or $row.size -gt 8GB){throw '回执资源条目无效'}
        $paths[$row.path]=$true
    }
    return $receipt
}
$old=Read-HotfixReceipt $previous
$new=Read-HotfixReceipt "$ReleaseRoot\Delivery.json"
if([int]$new.contentVersion -le [int]$old.contentVersion -or $new.appVersion -cne $old.appVersion -or
   $new.archiveId -cne $old.archiveId){throw '仅支持同母包和同回放规则的更高资源版本'}
$existing=@{}
foreach($row in $old.files){$existing[$row.sha256]=$row.path}
$rows=@{}
$bytes=0L
$sent=@{}
$drop=Join-Path ([IO.Path]::GetDirectoryName($Output)) ('.Hotfix-'+[Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory("$drop\Payload")
foreach($row in $new.files){
    $path=$row.path
    $hash=$row.sha256
    $rows[$path]=$row
    $source="$ReleaseRoot\Content\$path"
    if(!$existing.ContainsKey($hash) -and !$sent.ContainsKey($hash)){
        if((Get-LocalDigest $source) -cne $hash -or [IO.FileInfo]::new($source).Length -ne $row.size){throw "增量文件验证失败 $path"}
        [IO.File]::Copy($source,"$drop\Payload\$hash")
        if((Get-LocalDigest "$drop\Payload\$hash") -cne $hash){throw '复制增量文件后核验失败'}
        $bytes+=$row.size
        $sent[$hash]=$true
    }
}
foreach($name in 'Windows','AndroidEtc2'){
    $baseline=@($old.platforms|Where-Object name -CEQ $name).baselineId
    $folder="$ReleaseRoot\Content\$name"
    foreach($item in 'manifest.json','manifest.sig','ReplayIdentity.json'){
        if((Get-LocalDigest "$folder\$item") -cne $rows["$name/$item"].sha256){throw '清单或身份摘要与回执不一致'}
    }
    $identity=[IO.File]::ReadAllText("$folder\ReplayIdentity.json")|ConvertFrom-Json
    $manifest=[IO.File]::ReadAllText("$folder\manifest.json")|ConvertFrom-Json
    $native=if($name -eq 'Windows'){'StandaloneWindows64'}else{'Android'}
    if($identity.baselineId -cne $baseline -or $identity.platform -cne $native -or $identity.packageVersion -cne "foundation-$($new.contentVersion)" -or
        $identity.archiveId -cne $old.archiveId -or $manifest.version -ne $new.contentVersion -or $manifest.schemaVersion -ne 3 -or $manifest.protocolVersion -ne 1 -or
        @($new.platforms|Where-Object name -CEQ $name).baselineId -cne $baseline){throw "平台、母包或规则信息不匹配 $name"}
    $unique=@{}
    foreach($item in $manifest.files){
        $path="$name/$($item.path)"
        if($unique.ContainsKey($path) -or $rows[$path].sha256 -cne $item.sha256 -or $rows[$path].size -ne $item.size){throw '清单与回执不一致'}
        $unique[$path]=$true
    }
    if(@($rows.Keys |Where-Object { $_.StartsWith("$name/") }).Count -ne ($unique.Count+2)){throw '回执包含额外文件'}
}
[IO.File]::Copy("$ReleaseRoot\Delivery.json","$drop\Delivery.json")
if((Get-LocalDigest "$drop\Delivery.json") -cne $next){throw '导出期间交付回执已变化'}
$script=[IO.File]::ReadAllText("$PSScriptRoot\Switch.ps1").Replace('@OldReceipt@',$prior).Replace('@NewReceipt@',$next).Replace('@ProgramHash@',$HostDigest.ToLowerInvariant())
$script=$script.Replace('@HostFolder@',$HostFolder).Replace('@Previous@',[string]$old.contentVersion).Replace('@Target@',[string]$new.contentVersion)
$script=$script.Replace('@OnlineOnly@',$OnlineOnly.IsPresent.ToString())
[IO.File]::WriteAllText("$drop\Switch.ps1",$script,[Text.UTF8Encoding]::new($true))
foreach($mode in 'Preflight','Apply','Rollback'){
    if($OnlineOnly -and $mode -eq 'Rollback'){continue}
    $cmd=@('@echo off','setlocal DisableDelayedExpansion',('"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -ExecutionPolicy RemoteSigned -File "%~dp0Switch.ps1" -Mode '+$mode),'if errorlevel 1 (pause & exit /b 1)','pause')
    [IO.File]::WriteAllLines("$drop\$mode.cmd",$cmd,[Text.Encoding]::ASCII)
}
[IO.Directory]::Move($drop,$Output)
Write-Output "R$($old.contentVersion) -> R$($new.contentVersion) files=$($rows.Count) deltaFiles=$($sent.Count) deltaBytes=$bytes transfer=$Output"
