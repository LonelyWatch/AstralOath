#requires -Version 7.4
$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
. (Join-Path $PSScriptRoot 'R53Upgrade.Data.ps1')

$journal = @(Get-ChildItem (Join-Path $repo 'Server/Host/Foundation/Migrations') -Filter '*.sql' | Sort-Object Name | ForEach-Object {
    $sql = [IO.File]::ReadAllText($_.FullName).Replace("`r`n","`n")
    $digest = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($sql)))
    $_.Name + "`t" + $digest
})
if ($journal.Count -ne 37) { throw 'The R58 rehearsal expects the 037 schema.' }
$progress = [ordered]@{arena_player='unchanged';hero_growth_item_config='unchanged'}
Assert-LocalUpgradeSchema 58 $journal $journal $progress $progress
foreach ($case in @('old-schema','new-migration','modified-journal','modified-data')) {
    $before = $journal
    $after = @($journal)
    $observed = $progress
    switch ($case) {
        'old-schema' { $before = $journal[0..35] }
        'new-migration' { $after += '038_unexpected.sql' }
        'modified-journal' { $after[10] += '1' }
        'modified-data' { $observed = [ordered]@{arena_player='changed';hero_growth_item_config='unchanged'} }
    }
    $rejected = $false
    try { Assert-LocalUpgradeSchema 58 $before $after $progress $observed }
    catch { $rejected = $true }
    if (!$rejected) { throw "R58 accepted an incompatible fixture: $case" }
}
Write-Output 'R58 client-only rehearsal passed: 037 journal and progress retained, four incompatible fixtures rejected.'
