#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
. (Join-Path $repo 'Tools/Config/ValidatBattCatal7888.ps1')
function Read-SourceTable($name) {
    ([IO.File]::ReadAllText((Join-Path $repo "Config/Tables/$name.csv")) -replace '\A##,','note,') | ConvertFrom-Csv
}
$effects = Read-SourceTable battle_skill_effects
$skills = Read-SourceTable battle_skills
$checked = 0
foreach ($form in $script:BattleRelease9Forms.Keys) {
    $row = @($effects | Where-Object id -CEQ $form)
    if ($row.Count -ne 1) { throw "Missing reviewed row $form." }
    $row = $row[0]
    foreach ($field in @('order','turns','value','chanceBp','chanceBonusBp')) { $row.$field = [int]$row.$field }
    $skill = $skills | Where-Object id -CEQ $row.skillId
    if (-not (Confirm-BattleBatch09Effect $skill $row $row.order)) { throw "Missing source operands for $form." }
    foreach ($field in @('phase', 'operation', 'recipient', 'status', 'turns', 'value', 'chanceBp', 'condition', 'chanceBonusStatus', 'chanceBonusBp')) {
        $changed = $row.PSObject.Copy()
        $changed.$field = if ($field -in @('turns','value','chanceBp','chanceBonusBp')) { [int]$row.$field + 1 } else { 'invalid' }
        $caught = $false
        try { [void](Confirm-BattleBatch09Effect $skill $changed $row.order) } catch { $caught = $true }
        if (-not $caught) { throw "Accepted altered $field on $form." }
        $checked++
    }
}
if ($checked -eq 0) { throw 'No B09 effect operands were verified.' }
Write-Output "$($script:BattleRelease9Forms.Count) B09 effect forms and $checked operand mutations checked."
