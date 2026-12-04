#requires -Version 7.0
$ErrorActionPreference='Stop'
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
. (Join-Path $repo 'Tools/Config/ValidatBattCatal7888.ps1')
function Effect($operation,$phase,$status,$turns,$value){[pscustomobject]@{id='fixture';operation=$operation;phase=$phase;recipient='self';status=$status;turns=$turns;value=$value;chanceBp=10000;condition='none'}}
$valid=@(
 (Effect reflect_on_critical passive none 0 3000),
 (Effect readiness_single_ally after_ally_damaged none 0 1500),
 (Effect defense_on_attacked on_attacked none 3 670),
 (Effect defense_every_hits on_attacked DefenseUp 2 4),
 (Effect reduce_third_cooldown on_evasion none 0 1),
 (Effect apply_status on_evasion SpeedUp 2 3000))
$proc=Effect attacked_status_proc on_attacked Stealth 1 0;$proc.chanceBp=7000;$valid+=$proc
$valid+=(Effect heal_target_health turn_start none 0 500)
foreach($row in $valid){Confirm-BattleExtendedEffect -Effect $row}
$invalid=@()
$row=Effect reflect_on_critical passive none 0 0;$invalid+=$row
$row=Effect reflect_on_critical passive none 0 10001;$invalid+=$row
$row=Effect reflect_on_critical passive none 0 3000;$row.chanceBp=5000;$invalid+=$row
$row=Effect readiness_single_ally after_ally_damaged none 0 1500;$row.recipient='enemies';$invalid+=$row
$invalid+=(Effect defense_on_attacked on_attacked none 4 670)
$invalid+=(Effect defense_every_hits on_attacked AttackUp 2 4)
$invalid+=(Effect reduce_third_cooldown on_evasion none 0 2)
$invalid+=(Effect apply_status on_evasion SpeedUp 2 1000)
$row=Effect attacked_status_proc on_attacked Stealth 1 0;$row.chanceBp=0;$invalid+=$row
$invalid+=(Effect attacked_status_proc on_attacked DefenseUp 1 0)
$row=Effect heal_target_health turn_start none 0 500;$row.recipient='allies';$invalid+=$row
foreach($row in $invalid){$rejected=$false;try{Confirm-BattleExtendedEffect -Effect $row}catch{$rejected=$true};if(-not $rejected){throw "Invalid new effect was accepted: $($row.operation)."}}
Write-Output 'Extended effects passed: eight source-shaped valid cases and eleven invalid argument boundaries.'
