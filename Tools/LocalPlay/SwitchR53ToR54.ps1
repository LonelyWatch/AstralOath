#requires -Version 7.4
[CmdletBinding()]param([ValidateSet('Preflight','Activate','Rollback')][string]$Mode='Preflight', [ValidateSet(54,55,56,57,58,59)][int]$ContentVersion=54)
# AstralOath naming bootstrap
. (& {
    $__nameDirect = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../Naming/NonCsRewrite.ps1'))
    if ([IO.File]::Exists($__nameDirect)) { return $__nameDirect }
    $__nameAnchor = [IO.Path]::GetFullPath($PSScriptRoot)
    while ($__nameAnchor) {
        $__nameCandidate = Join-Path $__nameAnchor 'Tools/Naming/NonCsRewrite.ps1'
        if ([IO.File]::Exists($__nameCandidate)) { return $__nameCandidate }
        $__nameParent = [IO.Directory]::GetParent($__nameAnchor)
        $__nameAnchor = if ($__nameParent) { $__nameParent.FullName } else { '' }
    }
    $__nameRepository = Get-Variable -Name Repository -ValueOnly -ErrorAction SilentlyContinue
    if ($__nameRepository -is [string] -and $__nameRepository) {
        $__nameCandidate = Join-Path $__nameRepository 'Tools/Naming/NonCsRewrite.ps1'
        if ([IO.File]::Exists($__nameCandidate)) { return $__nameCandidate }
    }
    throw 'The owning project naming helper is unavailable.'
})

$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
. (Resolve-NamePath -Path (Join-Path $PSScriptRoot 'R53Upgrade.Data.ps1') -Executable)
. (Resolve-NamePath -Path (Join-Path $PSScriptRoot 'LocalUpgrade.Process.ps1') -Executable)
$previous=$ContentVersion-1
$oldRoot=Join-Path $repo ".artifacts/windows-r$previous"
$newRoot=Join-Path $repo ".artifacts/windows-r$ContentVersion"
$upgradeDll=Join-Path $newRoot 'backend/AstralOath.Server.dll'
$upgradeEvidence=Join-Path $repo ".artifacts/arena-r$ContentVersion"
$upgradePrivate=Join-Path $upgradeEvidence 'private/upgrade'
[IO.Directory]::CreateDirectory((Resolve-NamePath -Path $upgradePrivate -Write)) | Out-Null
$entry52=Join-Path $repo '.artifacts/windows-r52/local/Start-R52IsolatedTrial.ps1'
$previousEntry=Join-Path $oldRoot "local/Start-R${previous}IsolatedTrial.ps1"
$redirects=@($entry52)
for ($version=53;$version -lt $previous;$version++) {
    $redirects+=Join-Path $repo ".artifacts/windows-r$version/local/Start-R${version}IsolatedTrial.ps1"
}
$next=Join-Path $newRoot "local/Start-R${ContentVersion}IsolatedTrial.ps1"
$shim=Join-Path $PSScriptRoot "R${ContentVersion}-UpgradeExistingEntry.ps1"
$priorShim=Join-Path $PSScriptRoot "R${previous}-UpgradeExistingEntry.ps1"
$savedEntry=Join-Path $upgradePrivate "Start-R${previous}IsolatedTrial.ps1"
$nativeStore='D:/AstralOathData/windows-native/LocalLow/AstralOath/AstralOath/FoundationContent/4bc3fc1a8d35492697d357f385c98e6d'
$migrationQuery='SELECT version,HEX(checksum) FROM foundation_migrations ORDER BY version'

function Assert-R54Pin([string]$Root,[int]$Version) {
    $pin=Get-Content -Raw -LiteralPath (Resolve-NamePath -Path (Join-Path $Root 'local/trial-identity.json')) | ConvertFrom-Json
    if ($pin.version -ne $Version -or $pin.appVersion -cne '0.1.28' -or $pin.baselineId -cne '4bc3fc1a8d35492697d357f385c98e6d') { throw 'Unexpected player baseline or package version.' }
    foreach ($item in @{backendSha256='backend/AstralOath.Server.dll';manifestSha256='release/manifest.json';signatureSha256='release/manifest.sig';clientSha256='client/AstralOath.exe';baselineSha256='client/player-baseline.json'}.GetEnumerator()) {
        if ((Get-FileHash -LiteralPath (Resolve-NamePath -Path (Join-Path $Root $item.Value))).Hash -cne $pin.($item.Key)) { throw "Package identity mismatch: $($item.Value)." }
    }
    if ($Version -ge 55 -and (Get-FileHash -LiteralPath (Resolve-NamePath -Path (Join-Path $Root 'backend/AstralOath.Battle.dll'))).Hash -cne $pin.battleSha256) {throw 'Shared battle assembly differs from package identity.'}
    if ($Version -eq 59 -and (Get-FileHash -LiteralPath (Resolve-NamePath -Path (Join-Path $Root 'backend/AstralOath.Shared.dll'))).Hash -cne $pin.sharedSha256) {throw 'Shared DTO assembly differs from the R59 package identity.'}
    $pin
}

function Get-R53ArchivedEntryHash {
    $zip=[IO.Compression.ZipFile]::OpenRead((Join-Path $oldRoot "AstralOath-R${previous}-Windows.zip"))
    try {
        $item=$zip.GetEntry("local/Start-R${previous}IsolatedTrial.ps1")
        if (!$item) {throw 'No original launcher in archive.'}
        $stream=$item.Open()
        try { [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream)) }
        finally { $stream.Dispose() }
    } finally { $zip.Dispose() }
}

function Assert-R53Online {
    foreach ($path in $redirects) {
        if ((Get-FileHash -LiteralPath (Resolve-NamePath -Path $path)).Hash -cne (Get-FileHash -LiteralPath (Resolve-NamePath -Path $priorShim)).Hash) {throw 'Original redirect changed.'}
    }
    if ((Get-FileHash -LiteralPath (Resolve-NamePath -Path $previousEntry)).Hash -cne (Get-R53ArchivedEntryHash)) {throw 'Original launcher changed.'}
    & (Resolve-NamePath -Path $entry52 -Executable) -VerifyOnly
    if (!(Get-UpgradeProcess 7852 $oldRoot) -or !(Get-UpgradeProcess 5392 $oldRoot)) {throw 'Source services must be running before cutover.'}
}

function Set-R53Entries {
    if ((Get-FileHash -LiteralPath (Resolve-NamePath -Path $savedEntry)).Hash -cne (Get-R53ArchivedEntryHash)) {throw 'Stored launcher does not match original archive.'}
    Set-UpgradeEntry $savedEntry $previousEntry
    foreach ($path in $redirects) {Set-UpgradeEntry $priorShim $path}
}

. (Resolve-NamePath -Path (Join-Path $PSScriptRoot 'LocalUpgrade.Cache.ps1') -Executable)

$guard=[Threading.Mutex]::new($false,'Local\AstralOath-IsolatedTrial-7852-5392')
$held=$false
$fenced=$false
$newStarting=$false
try {
    try {$held=$guard.WaitOne(30000)} catch [Threading.AbandonedMutexException] {$held=$true}
    if (!$held) {throw 'Another launcher is using the game service.'}
    $oldPin=Assert-R54Pin $oldRoot $previous
    $shimHash=(Get-FileHash -LiteralPath (Resolve-NamePath -Path $shim)).Hash
    $active=(Get-FileHash -LiteralPath (Resolve-NamePath -Path $entry52)).Hash -ceq $shimHash
    if ($active) {
        foreach ($path in ($redirects + $previousEntry)) {
            if ((Get-FileHash -LiteralPath (Resolve-NamePath -Path $path)).Hash -cne $shimHash) {throw 'Partially installed launcher.'}
        }
        & (Resolve-NamePath -Path $next -Executable) -VerifyOnly
        if (!(Get-UpgradeProcess 5392 $newRoot) -or !(Get-UpgradeProcess 7852 $newRoot)) {throw 'Expected both target services.'}
        if ($Mode -ne 'Rollback') {Write-Output "R$ContentVersion is active."; return}
        if ((Get-Process -Name AstralOath -ErrorAction SilentlyContinue | Where-Object { $_.Path -and $_.Path.StartsWith((Join-Path $repo '.artifacts/windows-r'),[StringComparison]::OrdinalIgnoreCase) })) {throw 'Close the game normally before rollback.'}
        Restore-R53ClientState $oldPin
        Stop-UpgradeProcess 7852 $newRoot
        Stop-UpgradeProcess 5392 $newRoot
        Set-R53Entries
        & (Resolve-NamePath -Path $entry52 -Executable) -ServicesOnly
        Assert-R53Online
        Write-Output 'Original launchers, services, and client cache restored. Current player records retained.'
        return
    }
    Assert-R53Online
    if ($Mode -ne 'Activate') {Write-Output "R$previous is active."; return}
    $newPin=Assert-R54Pin $newRoot $ContentVersion
    if ($ContentVersion -eq 59 -and $oldPin.backendSha256 -ceq $newPin.backendSha256) {throw 'R59 requires its new published server host.'}
    if ($ContentVersion -eq 58 -and ($oldPin.backendSha256 -cne $newPin.backendSha256 -or $oldPin.battleSha256 -cne $newPin.battleSha256)) {throw 'R58 must reuse the verified R57 backend and battle binaries.'}
    if ((Get-FileHash -LiteralPath (Resolve-NamePath -Path $next)).Hash -cne (Get-FileHash -LiteralPath (Resolve-NamePath -Path (Join-Path $PSScriptRoot 'Start-R53IsolatedTrial.ps1'))).Hash) {throw 'Target launcher differs from release source.'}
    if ((Get-Process -Name AstralOath -ErrorAction SilentlyContinue | Where-Object { $_.Path -and $_.Path.StartsWith((Join-Path $repo '.artifacts/windows-r'),[StringComparison]::OrdinalIgnoreCase) })) {throw 'Close the game normally before activation.'}
    Save-R53ClientState $previous
    if (!(Test-Path -LiteralPath (Resolve-NamePath -Path $savedEntry))) {[IO.File]::Copy((Resolve-NamePath -Path $previousEntry),(Resolve-NamePath -Path $savedEntry -Write))}
    if ((Get-FileHash -LiteralPath (Resolve-NamePath -Path $savedEntry)).Hash -cne (Get-R53ArchivedEntryHash)) {throw 'Source launcher recovery copy mismatch.'}
    Stop-UpgradeProcess 7852 $oldRoot
    $fenced=$true
    $journal=@(Invoke-R53Sql $upgradeDb 'SELECT version FROM foundation_migrations ORDER BY version')
    $allowedCounts=@{54=@(29);55=@(30);56=@(30,34);57=(34..37);58=@(37);59=@(37)}[$ContentVersion]
    if ($journal.Count -notin $allowedCounts -or ($journal.Count -ge 30 -and $journal[29] -cne '030_merurin_reward_config.sql')) {throw 'Unexpected migration baseline.'}
    $backup=Backup-R53Existing "r$ContentVersion-fenced" $journal.Count
    $before=Get-R53Progress $upgradeDb -IncludeAttendance
    $migrations=@(Invoke-R53Sql $upgradeDb $migrationQuery)
    $restored=Restore-R53Rehearsal $backup
    Test-R53Progress $before (Get-R53Progress $restored -IncludeAttendance)
    $expectedR57=$null
    if ($ContentVersion -eq 57 -and $journal.Count -lt 37) {
        $expectedR57=Get-R53Progress $restored -IncludeAttendance -ProjectR57Defaults -FromMigrationCount $journal.Count
    }
    Invoke-R53Migration $restored
    $landed=@(Invoke-R53Sql $restored $migrationQuery)
    $rehearsed=Get-R53Progress $restored -IncludeAttendance
    Assert-LocalUpgradeSchema $ContentVersion $migrations $landed $before $rehearsed $expectedR57
    Invoke-R53Migration $upgradeDb
    Test-R53Progress $rehearsed (Get-R53Progress $upgradeDb -IncludeAttendance)
    if (($landed -join ',') -cne (@(Invoke-R53Sql $upgradeDb $migrationQuery) -join ',')) {throw 'Installed migration journal differs from the restored rehearsal.'}
    Stop-UpgradeProcess 5392 $oldRoot
    $newStarting=$true
    & (Resolve-NamePath -Path $next -Executable) -ServicesOnly
    $api=Get-UpgradeProcess 7852 $newRoot
    $feed=Get-UpgradeProcess 5392 $newRoot
    if (!$api -or !$feed) {throw 'New processes did not bind required ports.'}
    foreach ($path in ($redirects + $previousEntry)) {Set-UpgradeEntry $shim $path}
    foreach ($path in ($redirects + $previousEntry)) {& (Resolve-NamePath -Path $path -Executable) -VerifyOnly}
    [ordered]@{utc=[datetime]::UtcNow;contentVersion=$ContentVersion;baselineId=$newPin.baselineId;hostPid=$api.Id;feedPid=$feed.Id;hostSha256=$newPin.backendSha256;manifestSha256=$newPin.manifestSha256;backupVerified=$true;backupDigest=$backup.plaintextSha256;restoreVerified=$true;migrationCount=$landed.Count;restoredSchema=$restored;preservedTables=$before} | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Resolve-NamePath -Path (Join-Path $upgradeEvidence "r$ContentVersion-inplace-upgrade.json") -Write)
    $fenced=$false
    Write-Output "R$ContentVersion active at 5392/7852. Verified $($before.Count) data tables including attendance."
} catch {
    $original=$_
    if ($fenced) {
        if ($newStarting) {foreach ($port in @(7852,5392)) {Stop-UpgradeProcess $port $newRoot}}
        Set-R53Entries
        & (Resolve-NamePath -Path $entry52 -Executable) -ServicesOnly
        Assert-R53Online
    }
    throw $original
} finally {
    if ($held) {$guard.ReleaseMutex()}
    $guard.Dispose()
}
