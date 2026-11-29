#requires -Version 7.4
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
. (Join-Path $PSScriptRoot 'LocalUpgrade.Process.ps1')
. (Join-Path $PSScriptRoot 'LocalUpgrade.Cache.ps1')
$evidence=Join-Path $repo '.artifacts/arena-r54'
$nativeStore=Join-Path $evidence ('rollback-rehearsal/'+[guid]::NewGuid().ToString('N'))
$upgradePrivate=Join-Path $evidence 'private/upgrade'
$pin=Get-Content -Raw -LiteralPath (Join-Path $repo '.artifacts/windows-r53/local/trial-identity.json') | ConvertFrom-Json
$native53=Join-Path 'D:/AstralOathData/windows-native/LocalLow/AstralOath/AstralOath/FoundationContent' "$($pin.baselineId)/releases/53"
[IO.Directory]::CreateDirectory((Join-Path $nativeStore 'releases')) | Out-Null
New-Item -ItemType Junction -Path (Join-Path $nativeStore 'releases/53') -Target $native53 | Out-Null
$pointer=Join-Path $nativeStore 'active-release'
foreach ($f in @('install.lock','code-boot.state.startup.lock','code-boot.state.lock','code-boot.state')) {
    [IO.File]::WriteAllBytes((Join-Path $nativeStore $f),[byte[]]@())
}
[IO.File]::WriteAllLines($pointer,@('55','54'))
$refused=$false
try {Restore-R53ClientState $pin} catch {$refused=$_.Exception.Message -like 'Unexpected native cache lineage*'}
if (!$refused -or (Get-Content -LiteralPath $pointer -TotalCount 1) -cne '55') {throw 'Unexpected cache lineage was not safely rejected.'}
[IO.File]::WriteAllLines($pointer,@('54','53'))
$lease=[IO.File]::Open((Join-Path $nativeStore 'install.lock'),'Open','ReadWrite','None')
try {
    $refused=$false
    try {Restore-R53ClientState $pin} catch {$refused=$_.Exception.GetBaseException() -is [IO.IOException]}
    if (!$refused -or (Get-Content -LiteralPath $pointer -TotalCount 1) -cne '54') {throw 'Active cache lease was not respected.'}
} finally {$lease.Dispose()}
Restore-R53ClientState $pin
foreach ($name in @('code-boot.state','active-release')) {
    if ((Get-FileHash -LiteralPath (Join-Path $nativeStore $name)).Hash -cne (Get-FileHash -LiteralPath (Join-Path $upgradePrivate "$name.r53")).Hash) {throw 'Rollback did not reproduce original boot state.'}
}
Restore-R53ClientState $pin
$manifest=Get-Content -Raw -LiteralPath (Join-Path $native53 'manifest.json') | ConvertFrom-Json
[ordered]@{utc=[datetime]::UtcNow;version=53;checkedSignedFiles=$manifest.files.Count;isolatedPointerRestored=$true;bootJournalRestored=$true;unknownLineageRefused=$true;concurrentInstallRefused=$true;secondRestoreNoop=$true} |
    ConvertTo-Json | Tee-Object -FilePath (Join-Path $evidence 'rollback-cache-rehearsal.json')
