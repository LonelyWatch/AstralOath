#requires -Version 7.4
[CmdletBinding()]param([switch]$Activate)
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

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
. (Resolve-NamePath -Path (Join-Path $PSScriptRoot 'R53Upgrade.Data.ps1') -Executable)
$oldRoot = Join-Path $repo '.artifacts/windows-r52'
$newRoot = Join-Path $repo '.artifacts/windows-r53'
$entry = Join-Path $oldRoot 'local/Start-R52IsolatedTrial.ps1'
$next = Join-Path $newRoot 'local/Start-R53IsolatedTrial.ps1'
$shim = Join-Path $PSScriptRoot 'R53-UpgradeExistingEntry.ps1'

. (Resolve-NamePath -Path (Join-Path $PSScriptRoot 'LocalUpgrade.Process.ps1') -Executable)

$rehearsal = Get-Content -LiteralPath (Resolve-NamePath -Path (Join-Path $upgradeEvidence 'r52-upgrade-rehearsal.json')) -Raw | ConvertFrom-Json
if (!$rehearsal.contentsPreserved -or !$rehearsal.rollbackAndRetryVerified -or $rehearsal.tables -lt 60) { throw 'Backup migration/rollback rehearsal incomplete.' }
if ((Get-FileHash -LiteralPath (Resolve-NamePath -Path $entry)).Hash -ceq (Get-FileHash -LiteralPath (Resolve-NamePath -Path $shim)).Hash) {
    & (Resolve-NamePath -Path $entry -Executable) -ServicesOnly
    Write-Output 'R53 is already active.'
    return
}
$oldSource = Join-Path $PSScriptRoot 'Start-R52IsolatedTrial.ps1'
if ((Get-FileHash -LiteralPath (Resolve-NamePath -Path $entry)).Hash -cne (Get-FileHash -LiteralPath (Resolve-NamePath -Path $oldSource)).Hash) { throw 'Original R52 entry changed since packaging.' }
$guard = [Threading.Mutex]::new($false,'Local\AstralOath-IsolatedTrial-7852-5392')
$held = $false
$fenced = $false
$migrating = $false
$newStarted = $false
$oldCopy = $null
try {
    try { $held = $guard.WaitOne(15000) } catch [Threading.AbandonedMutexException] { $held = $true }
    if (!$held) { throw 'Another launcher is using the game service.' }
    $api = Get-UpgradeProcess 7852 $oldRoot
    $feed = Get-UpgradeProcess 5392 $oldRoot
    if (!$api -or !$feed) { throw 'Expected healthy original R52 services before activation.' }
    & (Resolve-NamePath -Path $entry -Executable) -VerifyOnly
    if (!$Activate) { Write-Output "Original launchers and processes verified. No change to port 7852/5392."; return }
    $newPin = Get-Content -Raw -LiteralPath (Resolve-NamePath -Path (Join-Path $newRoot 'local/trial-identity.json')) | ConvertFrom-Json
    if ($newPin.version -ne 53 -or $newPin.appVersion -cne '0.1.28' -or $newPin.baselineId -cne '4bc3fc1a8d35492697d357f385c98e6d' -or
        (Get-FileHash (Resolve-NamePath -Path $upgradeDll)).Hash -cne $newPin.backendSha256 -or
        (Get-FileHash (Resolve-NamePath -Path (Join-Path $newRoot 'release/manifest.json'))).Hash -cne $newPin.manifestSha256 -or
        (Get-FileHash (Resolve-NamePath -Path (Join-Path $newRoot 'release/manifest.sig'))).Hash -cne $newPin.signatureSha256 -or
        (Get-FileHash (Resolve-NamePath -Path (Join-Path $newRoot 'client/AstralOath.exe'))).Hash -cne $newPin.clientSha256) { throw 'Incomplete original-baseline signed R53 staged package.' }
    $oldCopy = Join-Path $upgradePrivate ("entry-R52-" + [guid]::NewGuid().ToString('N') + '.ps1')
    [IO.File]::Copy((Resolve-NamePath -Path $entry),(Resolve-NamePath -Path $oldCopy -Write))
    Stop-UpgradeProcess 7852 $oldRoot
    $fenced = $true
    $backup = Backup-R53Existing fenced
    $before = Get-R53Progress $upgradeDb
    $safetyDb = Restore-R53Rehearsal $backup
    Test-R53Progress $before (Get-R53Progress $safetyDb)
    $oldFlags = @(Invoke-R53Sql $safetyDb 'SELECT HEX(id) FROM arena_tower_battle WHERE quick=1 ORDER BY id')
    $migrating = $true
    Invoke-R53Migration $upgradeDb
    $after = Get-R53Progress $upgradeDb
    Test-R53Progress $before $after
    Stop-UpgradeProcess 5392 $oldRoot
    $newStarted = $true
    & (Resolve-NamePath -Path $next -Executable) -Repository $repo -TrialRoot $newRoot -ServicesOnly
    $actualApi = Get-UpgradeProcess 7852 $newRoot
    $actualFeed = Get-UpgradeProcess 5392 $newRoot
    if (!$actualApi -or !$actualFeed) { throw 'New services did not bind required ports.' }
    Set-UpgradeEntry $shim
    & (Resolve-NamePath -Path $entry -Executable) -VerifyOnly
    [ordered]@{state='ready';utc=[datetime]::UtcNow;ports=@(7852,5392);migrationVersions=@(28,29);contentVersion=53;appVersion='0.1.28';baselineId=$newPin.baselineId;backupSha256=$backup.plaintextSha256;rollbackCopy=[IO.Path]::GetFileName($oldCopy);recoverySchema=$safetyDb;backendPid=$actualApi.Id;feedPid=$actualFeed.Id;restoredBackupVerified=$true;preservedTables=$after;manifestSha256=$newPin.manifestSha256} | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Resolve-NamePath -Path (Join-Path $upgradeEvidence 'r52-inplace-upgrade.json') -Write)
    $fenced=$false
    Write-Output "R53 active on 7852/5392. Verified $($after.Count) pre-existing data tables."
} catch {
    $original = $_
    if ($fenced) {
        if ($newStarted) {
            foreach ($port in @(7852,5392)) { Stop-UpgradeProcess $port $newRoot }
        }
        if ($migrating) { Restore-R52BattleMode $upgradeDb $oldFlags }
        Set-UpgradeEntry $oldCopy
        & (Resolve-NamePath -Path $entry -Executable) -ServicesOnly
    }
    throw $original
} finally {
    if ($held) { $guard.ReleaseMutex() }
    $guard.Dispose()
}
