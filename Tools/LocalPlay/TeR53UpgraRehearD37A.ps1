#requires -Version 7.4
[CmdletBinding()]param()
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
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
. (Resolve-NamePath -Path (Join-Path $PSScriptRoot 'R53Upgrade.Data.ps1') -Executable)
$receiptPath = Join-Path $upgradeEvidence 'online-backup.json'
if (Test-Path -LiteralPath (Resolve-NamePath -Path $receiptPath)) {
    $receipt = Get-Content -LiteralPath (Resolve-NamePath -Path $receiptPath) -Raw | ConvertFrom-Json
} else {
    if ((Invoke-R53Sql $upgradeDb "SELECT COUNT(*) FROM foundation_migrations WHERE version LIKE '028%'") -ne '0') { throw 'R52 pre-upgrade backup is required after activation.' }
    $receipt = Backup-R53Existing online
}
$db = Restore-R53Rehearsal $receipt
$before = Get-R53Progress $db
$flags = @(Invoke-R53Sql $db "SELECT HEX(id) FROM arena_tower_battle WHERE quick=1 ORDER BY id")
Invoke-R53Migration $db
$after = Get-R53Progress $db
Test-R53Progress $before $after
Restore-R52BattleMode $db $flags
Test-R53Progress $before (Get-R53Progress $db)
Invoke-R53Migration $db
Test-R53Progress $before (Get-R53Progress $db)
[ordered]@{restoredSchema=$db;backupSha256=$receipt.plaintextSha256;contentsPreserved=$true;rollbackAndRetryVerified=$true;tables=$after.Count;digests=$after;utc=[datetime]::UtcNow} |
    ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Resolve-NamePath -Path (Join-Path $upgradeEvidence 'r52-upgrade-rehearsal.json') -Write)
Write-Output "Restored backup, applied migrations 028/029, verified $($after.Count) tables."
