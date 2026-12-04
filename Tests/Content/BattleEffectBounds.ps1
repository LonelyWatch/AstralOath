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
$valid+=(Effect passive_attack_fixed passive none 0 5000)
$valid+=(Effect passive_critical_resistance_fixed passive none 0 7000)
$valid+=(Effect passive_effect_resistance_fixed passive none 0 5000)
$valid+=(Effect passive_dual_chance passive none 0 500)
$row=Effect reduce_debuff_durations before_attack none 0 1;$row.recipient='allies';$valid+=$row
$row=Effect readiness after_caster_attack none 0 1000;$row.recipient='other_allies';$row.condition='attack_hit';$valid+=$row
$row=Effect readiness after_caster_attack none 0 2500;$row.recipient='allies';$row.condition='dual_attack';$valid+=$row
$valid+=(Effect stack_attack_momentum after_caster_attack AttackMomentum 5 1000)
$valid+=(Effect stack_speed_momentum after_caster_attack SpeedMomentum 5 1500)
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
$invalid+=(Effect passive_attack_fixed passive none 0 0)
$invalid+=(Effect passive_attack_fixed passive none 0 10001)
$row=Effect passive_critical_resistance_fixed passive none 0 7000;$row.chanceBp=5000;$invalid+=$row
$invalid+=(Effect passive_effect_resistance_fixed passive none 1 5000)
$row=Effect passive_dual_chance passive none 0 500;$row.recipient='allies';$invalid+=$row
$row=Effect reduce_debuff_durations before_attack none 0 1;$row.recipient='targets';$invalid+=$row
$row=Effect reduce_debuff_durations impact none 0 1;$row.recipient='allies';$invalid+=$row
$row=Effect reduce_debuff_durations before_attack none 0 0;$row.recipient='allies';$invalid+=$row
$row=Effect readiness after_caster_attack none 0 1000;$row.recipient='other_allies';$row.condition='none';$invalid+=$row
$row=Effect readiness after_caster_attack none 0 2500;$row.recipient='enemies';$row.condition='dual_attack';$invalid+=$row
$row=Effect readiness after_caster_attack none 0 2500;$row.recipient='allies';$row.condition='dual_attack';$row.chanceBp=5000;$invalid+=$row
$invalid+=(Effect stack_attack_momentum after_caster_attack SpeedMomentum 5 1000)
$invalid+=(Effect stack_speed_momentum after_caster_attack AttackMomentum 5 1500)
$invalid+=(Effect stack_attack_momentum after_caster_attack AttackMomentum 4 1000)
$invalid+=(Effect stack_speed_momentum after_caster_attack SpeedMomentum 5 0)
$invalid+=(Effect stack_attack_momentum after_caster_attack AttackMomentum 5 10001)
$invalid+=(Effect stack_speed_momentum after_attack SpeedMomentum 5 1500)
$row=Effect stack_attack_momentum after_caster_attack AttackMomentum 5 1000;$row.recipient='allies';$invalid+=$row
$row=Effect stack_speed_momentum after_caster_attack SpeedMomentum 5 1500;$row.condition='dual_attack';$invalid+=$row
foreach($row in $invalid){$rejected=$false;try{Confirm-BattleExtendedEffect -Effect $row}catch{$rejected=$true};if(-not $rejected){throw "Invalid new effect was accepted: $($row.operation)."}}
Write-Output ("Extended effects passed: {0} source-shaped valid cases and {1} invalid argument boundaries." -f $valid.Count,$invalid.Count)
