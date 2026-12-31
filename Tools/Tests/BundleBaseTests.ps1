#requires -Version 7
param([string]$BaseBuildRun, [string]$Trust)
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
. "$PSScriptRoot/../Content/BundleBase.ps1"
$artifacts=[IO.Path]::GetFullPath("$PSScriptRoot/../../.artifacts")
# script 为一次基线查询，必须拒绝才通过。无返回值。
function Assert-Rejected([scriptblock]$script){
    try { & $script | Out-Null } catch { return }
    throw 'Accepted an invalid bundle reference.'
}
Assert-Rejected { Resolve-BundleReference $artifacts "$artifacts/QuickPackage/Runinvalid" '' Win64 88 $Trust }
Assert-Rejected { Resolve-BundleReference $artifacts "$artifacts/other" '' Win64 88 $Trust }
if($BaseBuildRun) {
    $complete=[IO.File]::ReadAllText("$BaseBuildRun/Complete.json")|ConvertFrom-Json
    foreach ($target in $complete.targets) {
        $version=[long]$target.contentVersion
        $result=Resolve-BundleReference $artifacts $BaseBuildRun '' $target.variant ($version+1) $Trust
        if ($result.release -cne $target.release -or -not [IO.File]::Exists($result.report)) { throw 'Target lookup failed.' }
        Assert-Rejected { Resolve-BundleReference $artifacts $BaseBuildRun '' $target.variant $version $Trust }
        Assert-Rejected { Resolve-BundleReference $artifacts $BaseBuildRun $target.release $target.variant ($version+1) $Trust }
    }
    $auto=Resolve-BundleReference $artifacts '' $complete.targets[0].release $complete.targets[0].variant ($version+1) $Trust
    if ($auto.release -cne $complete.targets[0].release) {throw 'Daily reference lookup failed.'}
    Assert-Rejected { Resolve-BundleReference $artifacts $BaseBuildRun '' Android-ASTC ($version+1) $Trust }
}
'Bundle references passed'
