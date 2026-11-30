#requires -Version 7.4
# Restore the sealed R55 validation backup to a fresh local schema. The live trial is never a migration target.
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
$repo=(Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../..')).Path
. (Join-Path $PSScriptRoot 'R53Upgrade.Data.ps1')
$source=Join-Path $repo '.artifacts/arena-r55'
$upgradeEvidence=Join-Path $repo '.artifacts/arena-r56'
$upgradePrivate=Join-Path $upgradeEvidence 'private/rehearsal'
$upgradeDll=Join-Path $repo '.artifacts/windows-r56/backend/AstralOath.Server.dll'
[IO.Directory]::CreateDirectory($upgradePrivate) | Out-Null
$receipt=Get-Content -LiteralPath (Join-Path $source 'r55-fenced-backup.json') -Raw | ConvertFrom-Json
if ($receipt.onlineBackup -cnotmatch '^r55-fenced-030-[0-9-]+\.sql\.dpapi$') {throw 'Unexpected R55 source backup.'}
Copy-Item -LiteralPath (Join-Path $source ('private/upgrade/'+$receipt.onlineBackup)) -Destination $upgradePrivate -Force
$db=Restore-R53Rehearsal $receipt
if ($db -cnotmatch '^astraloath_r53_rehearsal_[a-f0-9]{12}$') {throw 'Refusing to test against a non-rehearsal schema.'}
$query='SELECT version,HEX(checksum) FROM foundation_migrations ORDER BY version'
$oldJournal=@(Invoke-R53Sql $db $query)
$oldState=Get-R53Progress $db -IncludeAttendance
Invoke-R53Migration $db
$newJournal=@(Invoke-R53Sql $db $query)
$newState=Get-R53Progress $db -IncludeAttendance
Assert-LocalUpgradeSchema 56 $oldJournal $newJournal $oldState $newState
$wrongJournal=[string[]]$newJournal.Clone()
$wrongJournal[0]=$wrongJournal[0]+'0'
try {
    Assert-LocalUpgradeSchema 56 $oldJournal $wrongJournal $oldState $newState
    throw 'Accepted a changed legacy migration.'
} catch {if ($_.Exception.Message -cne 'An existing migration checksum changed.') {throw}}
$legacyTable=@($oldState.Keys)[0]
$original=$newState[$legacyTable]
try {
    $newState[$legacyTable]=[ordered]@{rows=$original.rows+1;sha256=$original.sha256}
    try {
        Assert-LocalUpgradeSchema 56 $oldJournal $newJournal $oldState $newState
        throw 'Accepted a changed player table.'
    } catch {if ($_.Exception.Message -cne 'Player progress differs across migration.') {throw}}
} finally {$newState[$legacyTable]=$original}
Invoke-R53Migration $db
Assert-LocalUpgradeSchema 56 $newJournal @(Invoke-R53Sql $db $query) $newState (Get-R53Progress $db -IncludeAttendance)
$caps=@(Invoke-R53Sql $db 'SELECT level_cap FROM hero_growth_star_limit_config ORDER BY stars')
if (($caps -join ',') -cne '15,20,30,40,50,60') {throw 'Missing expected progression limits.'}
$rows=[ordered]@{}
foreach ($table in $newState.Keys) {
    if (!$oldState.Contains($table)) {$rows[$table]=$newState[$table].rows}
}
[ordered]@{testedUtc=[datetime]::UtcNow;source='R55 backup';upgraded='R56';schema=$db;preservedTables=$oldState.Count;
    fromMigrations=$oldJournal.Count;toMigrations=$newJournal.Count;verifiedNewTables=$rows;
    levelCaps=$caps;idempotent=$true;rejectsChangedProgress=$true;rejectsChangedMigration=$true;
    hostSha256=(Get-FileHash -LiteralPath $upgradeDll).Hash} |
    ConvertTo-Json -Depth 5 | Tee-Object -FilePath (Join-Path $upgradeEvidence 'growth-upgrade-rehearsal.json')
