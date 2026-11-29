#requires -Version 7.4
[CmdletBinding()]param([ValidateSet('Preflight','Activate','Rollback')][string]$Mode='Preflight')
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
. (Join-Path $PSScriptRoot 'R53Upgrade.Data.ps1')
. (Join-Path $PSScriptRoot 'LocalUpgrade.Process.ps1')
$oldRoot=Join-Path $repo '.artifacts/windows-r53'
$newRoot=Join-Path $repo '.artifacts/windows-r54'
$upgradeDll=Join-Path $newRoot 'backend/AstralOath.Server.dll'
$upgradeEvidence=Join-Path $repo '.artifacts/arena-r54'
$upgradePrivate=Join-Path $upgradeEvidence 'private/upgrade'
[IO.Directory]::CreateDirectory($upgradePrivate) | Out-Null
$entry52=Join-Path $repo '.artifacts/windows-r52/local/Start-R52IsolatedTrial.ps1'
$entry53=Join-Path $oldRoot 'local/Start-R53IsolatedTrial.ps1'
$next=Join-Path $newRoot 'local/Start-R54IsolatedTrial.ps1'
$shim=Join-Path $PSScriptRoot 'R54-UpgradeExistingEntry.ps1'
$priorShim=Join-Path $PSScriptRoot 'R53-UpgradeExistingEntry.ps1'
$savedEntry=Join-Path $upgradePrivate 'Start-R53IsolatedTrial.ps1'
$nativeStore='D:/AstralOathData/windows-native/LocalLow/AstralOath/AstralOath/FoundationContent/4bc3fc1a8d35492697d357f385c98e6d'
$migrationQuery='SELECT version,HEX(checksum) FROM foundation_migrations ORDER BY version'

function Assert-R54Pin([string]$Root,[int]$Version) {
    $pin=Get-Content -Raw -LiteralPath (Join-Path $Root 'local/trial-identity.json') | ConvertFrom-Json
    if ($pin.version -ne $Version -or $pin.appVersion -cne '0.1.28' -or $pin.baselineId -cne '4bc3fc1a8d35492697d357f385c98e6d') { throw 'Unexpected player baseline or package version.' }
    foreach ($item in @{backendSha256='backend/AstralOath.Server.dll';manifestSha256='release/manifest.json';signatureSha256='release/manifest.sig';clientSha256='client/AstralOath.exe';baselineSha256='client/player-baseline.json'}.GetEnumerator()) {
        if ((Get-FileHash -LiteralPath (Join-Path $Root $item.Value)).Hash -cne $pin.($item.Key)) { throw "Package identity mismatch: $($item.Value)." }
    }
    $pin
}

function Get-R53ArchivedEntryHash {
    $zip=[IO.Compression.ZipFile]::OpenRead((Join-Path $oldRoot 'AstralOath-R53-Windows.zip'))
    try {
        $item=$zip.GetEntry('local/Start-R53IsolatedTrial.ps1')
        if (!$item) {throw 'No original R53 launcher in archive.'}
        $stream=$item.Open()
        try { [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream)) }
        finally { $stream.Dispose() }
    } finally { $zip.Dispose() }
}

function Assert-R53Online {
    if ((Get-FileHash -LiteralPath $entry52).Hash -cne (Get-FileHash -LiteralPath $priorShim).Hash -or
        (Get-FileHash -LiteralPath $entry53).Hash -cne (Get-R53ArchivedEntryHash)) {throw 'Original launcher changed.'}
    & $entry52 -VerifyOnly
    if (!(Get-UpgradeProcess 7852 $oldRoot) -or !(Get-UpgradeProcess 5392 $oldRoot)) {throw 'R53 services must be running before cutover.'}
}

function Set-R53Entries {
    if ((Get-FileHash -LiteralPath $savedEntry).Hash -cne (Get-R53ArchivedEntryHash)) {throw 'Stored R53 launcher does not match original archive.'}
    Set-UpgradeEntry $savedEntry $entry53
    Set-UpgradeEntry $priorShim $entry52
}

. (Join-Path $PSScriptRoot 'LocalUpgrade.Cache.ps1')

$guard=[Threading.Mutex]::new($false,'Local\AstralOath-IsolatedTrial-7852-5392')
$held=$false
$fenced=$false
$newStarting=$false
try {
    try {$held=$guard.WaitOne(30000)} catch [Threading.AbandonedMutexException] {$held=$true}
    if (!$held) {throw 'Another launcher is using the game service.'}
    $oldPin=Assert-R54Pin $oldRoot 53
    $shimHash=(Get-FileHash -LiteralPath $shim).Hash
    $active=(Get-FileHash -LiteralPath $entry52).Hash -ceq $shimHash
    if ($active) {
        if ((Get-FileHash -LiteralPath $entry53).Hash -cne $shimHash) {throw 'Partially installed launcher.'}
        & $next -VerifyOnly
        if (!(Get-UpgradeProcess 5392 $newRoot) -or !(Get-UpgradeProcess 7852 $newRoot)) {throw 'Expected both R54 services.'}
        if ($Mode -ne 'Rollback') {Write-Output 'R54 is active.'; return}
        if ((Get-Process -Name AstralOath -ErrorAction SilentlyContinue | Where-Object { $_.Path -and $_.Path.StartsWith((Join-Path $repo '.artifacts/windows-r'),[StringComparison]::OrdinalIgnoreCase) })) {throw 'Close the game normally before rollback.'}
        Restore-R53ClientState $oldPin
        Stop-UpgradeProcess 7852 $newRoot
        Stop-UpgradeProcess 5392 $newRoot
        Set-R53Entries
        & $entry52 -ServicesOnly
        Assert-R53Online
        Write-Output 'Original R53 launchers, services, and client cache restored. Current player records retained.'
        return
    }
    Assert-R53Online
    if ($Mode -ne 'Activate') {Write-Output 'R53 is active.'; return}
    $newPin=Assert-R54Pin $newRoot 54
    if ((Get-FileHash -LiteralPath $next).Hash -cne (Get-FileHash -LiteralPath (Join-Path $PSScriptRoot 'Start-R53IsolatedTrial.ps1')).Hash) {throw 'R54 launcher differs from release source.'}
    Save-R53ClientState
    if (!(Test-Path -LiteralPath $savedEntry)) {[IO.File]::Copy($entry53,$savedEntry)}
    if ((Get-FileHash -LiteralPath $savedEntry).Hash -cne (Get-R53ArchivedEntryHash)) {throw 'R53 launcher recovery copy mismatch.'}
    Stop-UpgradeProcess 7852 $oldRoot
    $fenced=$true
    $backup=Backup-R53Existing r54-fenced 29
    $before=Get-R53Progress $upgradeDb -IncludeAttendance
    $migrations=@(Invoke-R53Sql $upgradeDb $migrationQuery)
    $restored=Restore-R53Rehearsal $backup
    Test-R53Progress $before (Get-R53Progress $restored -IncludeAttendance)
    Invoke-R53Migration $restored
    if (($migrations -join ',') -cne (@(Invoke-R53Sql $restored $migrationQuery) -join ',')) {throw 'R54 unexpectedly changes the database schema.'}
    Test-R53Progress $before (Get-R53Progress $restored -IncludeAttendance)
    Invoke-R53Migration $upgradeDb
    Test-R53Progress $before (Get-R53Progress $upgradeDb -IncludeAttendance)
    if (($migrations -join ',') -cne (@(Invoke-R53Sql $upgradeDb $migrationQuery) -join ',')) {throw 'Original migration journal changed.'}
    Stop-UpgradeProcess 5392 $oldRoot
    $newStarting=$true
    & $next -ServicesOnly
    $api=Get-UpgradeProcess 7852 $newRoot
    $feed=Get-UpgradeProcess 5392 $newRoot
    if (!$api -or !$feed) {throw 'New processes did not bind required ports.'}
    Set-UpgradeEntry $shim $entry53
    Set-UpgradeEntry $shim $entry52
    & $entry52 -VerifyOnly
    & $entry53 -VerifyOnly
    [ordered]@{utc=[datetime]::UtcNow;contentVersion=54;baselineId=$newPin.baselineId;hostPid=$api.Id;feedPid=$feed.Id;hostSha256=$newPin.backendSha256;manifestSha256=$newPin.manifestSha256;backupVerified=$true;backupDigest=$backup.plaintextSha256;restoreVerified=$true;migrationCount=$migrations.Count;restoredSchema=$restored;preservedTables=$before} | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $upgradeEvidence 'r54-inplace-upgrade.json')
    $fenced=$false
    Write-Output "R54 active at 5392/7852. Verified $($before.Count) data tables including attendance."
} catch {
    $original=$_
    if ($fenced) {
        if ($newStarting) {foreach ($port in @(7852,5392)) {Stop-UpgradeProcess $port $newRoot}}
        Set-R53Entries
        & $entry52 -ServicesOnly
        Assert-R53Online
    }
    throw $original
} finally {
    if ($held) {$guard.ReleaseMutex()}
    $guard.Dispose()
}
