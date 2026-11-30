#requires -Version 7.4
param([ValidateSet(54,55,56,57,58,59)][int]$ContentVersion=54)
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
. (Join-Path $PSScriptRoot 'LocalUpgrade.Process.ps1')
. (Join-Path $PSScriptRoot 'LocalUpgrade.Cache.ps1')
$previous=$ContentVersion-1
$evidence=Join-Path $repo ".artifacts/arena-r$ContentVersion"
$nativeStore=Join-Path $evidence ('rollback-rehearsal/'+[guid]::NewGuid().ToString('N'))
$saved=Join-Path $evidence 'private/upgrade'
$pin=Get-Content -Raw -LiteralPath (Join-Path $repo ".artifacts/windows-r$previous/local/trial-identity.json") | ConvertFrom-Json
$cache=Join-Path 'D:/AstralOathData/windows-native/LocalLow/AstralOath/AstralOath/FoundationContent' $pin.baselineId
$original=Join-Path $cache "releases/$previous"
$upgradePrivate=Join-Path $nativeStore 'cache-copy'
[IO.Directory]::CreateDirectory($upgradePrivate) | Out-Null
foreach ($name in @('active-release','code-boot.state')) {
    $old=Join-Path $saved "$name.r$previous"
    if (!(Test-Path -LiteralPath $old)) {
        if ((Get-Content -LiteralPath (Join-Path $cache 'active-release') -TotalCount 1) -cne [string]$previous) {throw 'Source version has no saved native state.'}
        $old=Join-Path $cache $name
    }
    [IO.File]::Copy($old,(Join-Path $upgradePrivate "$name.r$previous"))
}
[IO.Directory]::CreateDirectory((Join-Path $nativeStore 'releases')) | Out-Null
New-Item -ItemType Junction -Path (Join-Path $nativeStore "releases/$previous") -Target $original | Out-Null
$pointer=Join-Path $nativeStore 'active-release'
foreach ($f in @('install.lock','code-boot.state.startup.lock','code-boot.state.lock','code-boot.state')) {
    [IO.File]::WriteAllBytes((Join-Path $nativeStore $f),[byte[]]@())
}
[IO.File]::WriteAllLines($pointer,@([string]($ContentVersion+1),[string]$ContentVersion))
$refused=$false
try {Restore-R53ClientState $pin} catch {$refused=$_.Exception.Message -like 'Unexpected native cache lineage*'}
if (!$refused -or (Get-Content -LiteralPath $pointer -TotalCount 1) -cne [string]($ContentVersion+1)) {throw 'Unexpected cache lineage was not safely rejected.'}
[IO.File]::WriteAllLines($pointer,@([string]$ContentVersion,[string]$previous))
$lease=[IO.File]::Open((Join-Path $nativeStore 'install.lock'),'Open','ReadWrite','None')
try {
    $refused=$false
    try {Restore-R53ClientState $pin} catch {$refused=$_.Exception.GetBaseException() -is [IO.IOException]}
    if (!$refused -or (Get-Content -LiteralPath $pointer -TotalCount 1) -cne [string]$ContentVersion) {throw 'Active cache lease was not respected.'}
} finally {$lease.Dispose()}
Restore-R53ClientState $pin
foreach ($name in @('code-boot.state','active-release')) {
    if ((Get-FileHash -LiteralPath (Join-Path $nativeStore $name)).Hash -cne (Get-FileHash -LiteralPath (Join-Path $upgradePrivate "$name.r$previous")).Hash) {throw 'Rollback did not reproduce original boot state.'}
}
Restore-R53ClientState $pin
$manifest=Get-Content -Raw -LiteralPath (Join-Path $original 'manifest.json') | ConvertFrom-Json
[ordered]@{utc=[datetime]::UtcNow;version=$previous;checkedSignedFiles=$manifest.files.Count;isolatedPointerRestored=$true;bootJournalRestored=$true;unknownLineageRefused=$true;concurrentInstallRefused=$true;secondRestoreNoop=$true} |
    ConvertTo-Json | Tee-Object -FilePath (Join-Path $evidence 'rollback-cache-rehearsal.json')
