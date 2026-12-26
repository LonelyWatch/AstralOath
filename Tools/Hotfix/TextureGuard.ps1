#requires -Version 7.4
# 前版是线上已验签 Delivery 回执，Batch 是本次 Verified 双端回执。两者均由 Build.ps1 核对。
# 优先取同一清单的本地发行目录，其次取验包目录的硬链接，不要求保留旧 Unity 工程或中间产物。
[CmdletBinding()]
param(
    [Parameter(Mandatory)]$Previous,
    [Parameter(Mandatory)]$Batch,
    [string]$Artifacts="$PSScriptRoot/../../.artifacts"
)
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
$target=@($Batch.targets | Where-Object variant -CEQ 'Android-ETC2')
$row=@($Previous.files | Where-Object path -CEQ 'AndroidEtc2/manifest.json')
if($target.Count -ne 1 -or $row.Count -ne 1){throw '安卓纹理检查需要唯一的 Android-ETC2 发行包和前版清单。'}
$version=[int]$Previous.contentVersion
$release=[IO.Path]::GetFullPath($target[0].release)
$root=[IO.Path]::GetFullPath("$Artifacts/Releases")
if([IO.Path]::GetDirectoryName($release) -ine $root -or
   [IO.Path]::GetFileName($release) -cnotmatch "\AAndroid-ETC2-v$([int]$target[0].contentVersion)-[a-f0-9]{32}\z"){
    throw '安卓发行目录与构建回执不符。'
}

$candidates=@(Get-ChildItem -LiteralPath $root -Directory -Filter "Android-ETC2-v$version-*" | ForEach-Object FullName)
if([IO.Directory]::Exists("$Artifacts/Hotfix/Verify")){
    $candidates+=@(Get-ChildItem -LiteralPath "$Artifacts/Hotfix/Verify" -Directory | ForEach-Object { "$($_.FullName)/Content/AndroidEtc2" })
}
$prior=$null
foreach($dir in $candidates){
    $file="$dir/manifest.json"
    if([IO.File]::Exists($file) -and (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ieq $row[0].sha256){
        $prior=$dir
        break
    }
}
if(!$prior){throw "找不到线上 R$version 的安卓资源。请恢复 .artifacts/Releases 或 .artifacts/Hotfix/Verify 中对应版本后重试。"}

$dotnet="$PSScriptRoot/../../.tools/dotnet/dotnet.exe"
if(![IO.File]::Exists($dotnet)){$dotnet='dotnet'}
$result=& $dotnet run --file "$PSScriptRoot/TextureGuard.cs" -- $prior $release 2>&1
if($LASTEXITCODE){throw "安卓纹理检查失败。$($result -join [Environment]::NewLine)"}
Write-Host ($result -join [Environment]::NewLine)
