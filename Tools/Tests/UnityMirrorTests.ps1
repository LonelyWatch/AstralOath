#requires -Version 7.4
# Project（string）为刚经 InvokeUnity -Mode Prepare 同步的构建镜像。返回 string，验证 Git 未保存的空资源目录及其 GUID 输入。
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Project)
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath($Project)
$assets = Join-Path $root 'Assets'
if (![IO.Directory]::Exists($assets)) { throw '缺少 Assets 目录' }
$count = 0
foreach ($tree in 'Assets','Packages','ProjectSettings','Shared','Config') {
  $path = Join-Path $root $tree
  if (![IO.Directory]::Exists($path)) { continue }
  foreach ($meta in [IO.Directory]::EnumerateFiles($path, '*.meta', [IO.SearchOption]::AllDirectories)) {
    $target = $meta.Substring(0, $meta.Length - 5)
    if ([IO.File]::Exists($target)) { continue }
    if ([IO.File]::ReadAllText($meta) -notmatch '(?m)^folderAsset:[ \t]+yes[ \t]*\r?$') { continue }
    if (![IO.Directory]::Exists($target)) { throw ('镜像缺失资源目录 ' + [IO.Path]::GetRelativePath($root, $target)) }
    $count++
  }
}
if (!$count) { throw '未发现可校验的 Unity 目录' }
Write-Output "Unity 镜像目录校验通过，共 $count 个。"
