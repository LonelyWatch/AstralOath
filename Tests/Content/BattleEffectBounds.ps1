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
foreach($sid in @('c2028.s3','c4034.s3')){$row=Effect reduce_debuff_durations before_attack none 0 2;$row.recipient='allies';$row|Add-Member skillId $sid;$valid+=$row}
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
$row=Effect reduce_debuff_durations before_attack none 0 2;$row.recipient='allies';$row|Add-Member skillId 'c1001.s3';$invalid+=$row
$row=Effect reduce_debuff_durations before_attack none 0 3;$row.recipient='allies';$row|Add-Member skillId 'c4034.s3';$invalid+=$row
$row=Effect reduce_debuff_durations after_attack none 0 2;$row.recipient='allies';$row|Add-Member skillId 'c4034.s3';$invalid+=$row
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

# Source-shaped reactive effects and cast-start facts.
function Row($op,$phase,$recipient,$status,$turns,$value,$condition='none',$chance=10000){[pscustomobject]@{id='fixture';operation=$op;phase=$phase;recipient=$recipient;status=$status;turns=$turns;value=$value;condition=$condition;chanceBp=$chance;chanceBonusBp=0}}
$valid=@(
 (Row damage_reduction damage_guard allies none 0 2500 all_target_attack),
 (Row healing_received_reduction passive enemies none 0 3500),
 (Row readiness after_enemy_non_attack self none 0 2000),
 (Row apply_status on_attacked_ready self AttackUp 1 5000),
 (Row apply_status on_attacked_ready self Barrier 1 0),
 (Row apply_status on_attacked attacker Burn 1 7000),
 (Row readiness_other_ally_attacked after_ally_damaged self none 0 900 other_ally_attacked),
 (Row reduce_cooldown_ally_death after_unit_defeated self none 0 5 other_ally_defeated),
 (Row heal_target_health impact targets none 0 1000 recipient_started_below_half),
 (Row heal_caster_attack impact targets none 0 7000 recipient_started_below_half),
 (Row heal_target_health impact targets none 0 700 recipient_started_debuffed),
 (Row cleanse_debuffed_ally_group turn_start allies none 0 1 none 8000),
 (Row awakened_cooldown_reduction impact self none 0 1),
 (Row heal_target_health impact allies none 0 700 recipient_started_debuffed))
foreach($v in $valid){Confirm-BattleExtendedEffect $v}
foreach($v in @($valid[1],$valid[6],$valid[7],$valid[11])){
 $bad=$v | Select-Object *;$bad.phase='after_attack';$invalidPhase=$bad
 try{Confirm-BattleExtendedEffect $invalidPhase;throw 'Phase accepted'}catch{if($_.Exception.Message -eq 'Phase accepted'){throw}}
}
$invalid=@()
foreach($v in $valid){
 foreach($field in @('recipient','status','turns','value','condition','chanceBp','chanceBonusBp')){
  $copy=$v | Select-Object *
  $bad=switch($field){recipient{'dead_allies'}status{'Poison'}turns{9}value{100001}condition{'caster_buffed'}chanceBp{0}chanceBonusBp{1}}
  $copy.$field=$bad
  # A mutation that removes the sole new-schema discriminator belongs to the legacy full-export validator.
  if (($field -eq 'condition' -and $v.condition -in @('all_target_attack','recipient_started_below_half','recipient_started_debuffed')) -or
      ($field -eq 'recipient' -and $v.recipient -eq 'attacker')) { continue }
  $invalid+=$copy
 }
}
$accepted=@();foreach($v in $invalid){$rejected=$false;try{Confirm-BattleExtendedEffect $v}catch{$rejected=$true};if(-not$rejected){$accepted+=$v}}
if($accepted.Count){throw ("Unsafe new effect arguments accepted: {0}/{1}; first={2}/{3}" -f $accepted.Count,$invalid.Count,$accepted[0].operation,$accepted[0].phase)}
Write-Output ("B05 effects passed: {0} source-shaped cases, {1} invalid boundaries." -f $valid.Count,$invalid.Count)

# B06 typed effects: reject wrong parameters without broadening legacy operation forms.
function B06Row($op,$phase,$recipient,$status,$turns,$value,$condition='none',$chance=10000) {
    [pscustomobject]@{id='b06.fixture';operation=$op;phase=$phase;recipient=$recipient;status=$status;turns=$turns;value=$value;condition=$condition;chanceBp=$chance;chanceBonusStatus='none';chanceBonusBp=0}
}
$b06Valid=@(
 (B06Row power_override impact self none 0 10000 caster_started_kiris_focus),
 (B06Row consume_cast_status after_attack self KirisFocus 0 0 caster_started_kiris_focus),
 (B06Row target_max_health_damage after_attack targets none 0 1000 recipient_started_asleep),
 (B06Row target_max_health_damage after_attack targets none 0 2000 recipient_started_asleep),
 (B06Row target_max_health_damage after_attack targets none 0 1000 recipient_started_asleep_unawakened),
 (B06Row target_max_health_damage after_attack targets none 0 2000 recipient_started_asleep_awakened),
 (B06Row targeted_damage_multiplier impact self none 0 3500),
 (B06Row transfer_debuff_all after_attack targets none 0 10 none 7500),
 (B06Row debuff_attack passive self none 0 2000),
 (B06Row debuff_speed passive self none 0 1000),
 (B06Row debuff_extra_turn after_attack self none 0 0 none 1000),
 (B06Row control_immunity passive self none 0 0),
 (B06Row random_enemy_status turn_start self Targeted 2 1500 none 8000),
 (B06Row outgoing_lifesteal passive allies none 0 500),
 (B06Row death_team_heal after_unit_defeated allies none 0 2000),
 (B06Row death_readiness after_unit_defeated self none 0 1000),
 (B06Row apply_status impact self KirisFocus 1 0),
 (B06Row apply_status after_attack lowest_health_ally ReviveBuff 2 3000 awakened_kill),
 (B06Row apply_status after_hit targets Poison 2 500 caster_not_started_kiris_focus 3500),
 (B06Row apply_status after_hit targets Poison 2 500 caster_started_kiris_focus),
 (B06Row extend_debuffs after_hit targets none 0 1 caster_not_started_kiris_focus),
 (B06Row extend_debuffs after_hit targets none 0 2 caster_started_kiris_focus),
 (B06Row reduce_own_cooldown after_attack self none 0 4 caster_health_at_least_eighty_percent))
foreach($v in $b06Valid){Confirm-BattleExtendedEffect -Effect $v}
$b06Invalid=@()
foreach($v in $b06Valid) {
    foreach($field in @('phase','recipient','status','turns','value','condition','chanceBp','chanceBonusStatus','chanceBonusBp')) {
        # Removing the only new-schema marker must be rejected by the full program/source pairing contract below.
        if (($v.operation -ceq 'apply_status' -and $field -ceq 'status' -and $v.status -cin @('KirisFocus','ReviveBuff')) -or
            ($v.operation -cin @('apply_status','extend_debuffs','reduce_own_cooldown') -and $v.status -cnotin @('KirisFocus','ReviveBuff') -and $field -ceq 'condition')) {continue}
        $bad=$v|Select-Object *
        $bad.$field=switch($field){phase{'before_attack'}recipient{'enemies'}status{'Burn'}turns{9}value{100001}condition{'caster_buffed'}chanceBp{0}chanceBonusStatus{'AttackDown'}chanceBonusBp{1}}
        $b06Invalid+=$bad
    }
}
# Exact awakened sleep pairing and cast-start focus channel forms.
$b06Invalid += B06Row target_max_health_damage after_attack targets none 0 2000 recipient_started_asleep_unawakened
$b06Invalid += B06Row target_max_health_damage after_attack targets none 0 1000 recipient_started_asleep_awakened
$b06Invalid += B06Row damage impact targets none 0 0 caster_started_kiris_focus
$b06Invalid += B06Row extend_debuffs after_hit targets none 0 1 caster_started_kiris_focus
$b06Invalid += B06Row apply_status after_hit targets Poison 3 500 caster_started_kiris_focus
$b06Invalid += B06Row reduce_own_cooldown after_attack self none 0 3 caster_health_at_least_eighty_percent
foreach($v in $b06Invalid){
    $rejected=$false
    try {Confirm-BattleExtendedEffect -Effect $v} catch {$rejected=$true}
    if(-not $rejected){throw "Unsafe B06 typed effect accepted: $($v.operation)/$($v.phase)/$($v.condition)."}
}
Write-Output ("B06 typed effects passed: {0} valid cases, {1} invalid parameter boundaries." -f $b06Valid.Count,$b06Invalid.Count)

# B06 source program pairings: missing a coupled effect must not silently change the skill.
function B06Program([object[]]$rows) {
    for($i=0;$i-lt$rows.Count;$i++) {$rows[$i]|Add-Member -NotePropertyName order -NotePropertyValue ($i+1) -Force}
    return ,$rows
}
function B06Skill($id,$cooldown=4) {[pscustomobject]@{id=$id;cooldownTurns=$cooldown}}
$damage=B06Row damage impact targets none 0 0
$gloomy=@((B06Row debuff_attack passive self none 0 2000),(B06Row debuff_speed passive self none 0 1000),(B06Row control_immunity passive self none 0 0))
$requiem=@((B06Row outgoing_lifesteal passive allies none 0 500),(B06Row death_team_heal after_unit_defeated allies none 0 2000),(B06Row death_readiness after_unit_defeated self none 0 1000))
$kiris=@($damage,(B06Row power_override impact self none 0 10000 caster_started_kiris_focus),(B06Row apply_status after_hit targets Poison 2 500 caster_not_started_kiris_focus 3500),
 (B06Row apply_status after_hit targets Poison 2 500 caster_started_kiris_focus),(B06Row apply_status after_hit targets Poison 2 500 caster_started_kiris_focus),(B06Row apply_status after_hit targets Poison 2 500 caster_started_kiris_focus),
 (B06Row consume_cast_status after_attack self KirisFocus 0 0 caster_started_kiris_focus))
$programCases=@(
 @{skill=(B06Skill c3074.s2);rows=$gloomy},
 @{skill=(B06Skill c3075.s2);rows=$requiem},
 @{skill=(B06Skill c3063.s1);rows=$kiris},
 @{skill=(B06Skill c3063.s2);rows=@($damage,(B06Row extend_debuffs after_hit targets none 0 1 caster_not_started_kiris_focus),(B06Row extend_debuffs after_hit targets none 0 2 caster_started_kiris_focus),(B06Row consume_cast_status after_attack self KirisFocus 0 0 caster_started_kiris_focus))},
 @{skill=(B06Skill c3063.s3);rows=@((B06Row apply_status impact self KirisFocus 1 0))},
 @{skill=(B06Skill c3073.s3);rows=@($damage,(B06Row target_max_health_damage after_attack targets none 0 1000 recipient_started_asleep_unawakened),(B06Row target_max_health_damage after_attack targets none 0 2000 recipient_started_asleep_awakened))},
 @{skill=(B06Skill c3074.s3);rows=@($damage,(B06Row transfer_debuff_all after_attack targets none 0 10 none 7500),(B06Row cleanse_all after_attack self none 0 0))},
 @{skill=(B06Skill c3072.s3);rows=@($damage,(B06Row team_lifesteal after_attack allies none 0 1500),(B06Row apply_status after_attack lowest_health_ally ReviveBuff 2 3000 awakened_kill))},
 @{skill=(B06Skill c3061.s2);rows=@($damage,(B06Row target_health_rate_bonus impact self none 0 500),(B06Row target_health_rate_bonus impact self none 0 350 soul_burn))},
 @{skill=(B06Skill c3062.s1);rows=@($damage,(B06Row reduce_cooldown after_attack self none 0 1 attack_critical))},
 @{skill=(B06Skill c3064.s2);rows=@($damage,(B06Row reduce_own_cooldown after_attack self none 0 4 caster_health_at_least_eighty_percent))},
 @{skill=(B06Skill c3065.s1);rows=@($damage,(B06Row targeted_damage_multiplier impact self none 0 3500))},
 @{skill=(B06Skill c3065.s2);rows=@((B06Row random_enemy_status turn_start self Targeted 2 1500 none 8000))},
 @{skill=(B06Skill c3065.s3);rows=@($damage,(B06Row apply_status after_hit targets Stun 1 0 caster_skill_not_awakened 8000),(B06Row apply_status after_hit targets Stun 2 0 caster_skill_awakened 8000))},
 @{skill=(B06Skill c3074.s1);rows=@($damage,(B06Row debuff_extra_turn after_attack self none 0 0 none 1000))},
 @{skill=(B06Skill c3071.s3);rows=@($damage,(B06Row apply_status after_attack self DefenseUp 2 6000))})
$pairingInvalid=0
foreach($case in $programCases) {
    $rows=B06Program $case.rows
    Confirm-BattleBatch06Program -Skill $case.skill -Program $rows
    $missing=@($rows|Select-Object -SkipLast 1)
    $rejected=$false;try{Confirm-BattleBatch06Program -Skill $case.skill -Program $missing}catch{$rejected=$true}
    if(-not $rejected){throw "Missing B06 paired effect accepted: $($case.skill.id)."};$pairingInvalid++
}
$swapped=B06Program @($damage,(B06Row cleanse_all after_attack self none 0 0),(B06Row transfer_debuff_all after_attack targets none 0 10 none 7500))
$rejected=$false;try{Confirm-BattleBatch06Program -Skill (B06Skill c3074.s3) -Program $swapped}catch{$rejected=$true}
if(-not $rejected){throw 'B06 cleanse-before-transfer accepted.'};$pairingInvalid++
Write-Output ("B06 program pairings passed: {0} valid programs, {1} invalid pairings." -f $programCases.Count,$pairingInvalid)
$enhanceCases=@(
 @{skill=(B06Skill c3061.s1);program=@($damage,(B06Row reduce_readiness after_hit targets none 0 1000));kind='damage_bp';values=@(500,1000,1500)},
 @{skill=(B06Skill c3061.s1);program=@($damage,(B06Row reduce_readiness after_hit targets none 0 1000));kind='readiness_bp';values=@(200,300)},
 @{skill=(B06Skill c3071.s2);program=@($damage,(B06Row reduce_readiness after_hit targets none 0 3500));kind='readiness_bp';values=@(1000)},
 @{skill=(B06Skill c3072.s1);program=@($damage,(B06Row team_lifesteal after_attack allies none 0 700));kind='healing_bp';values=@(1500)},
 @{skill=(B06Skill c3061.s2);program=@($damage);kind='cooldown_turns';values=@(1)},
 @{skill=(B06Skill c3061.s3);program=@();kind='soul_gain';values=@(2)},
 @{skill=(B06Skill c3074.s1);program=@($damage,(B06Row debuff_extra_turn after_attack self none 0 0 none 1000));kind='effect_chance_bp';values=@(200,300)},
 @{skill=(B06Skill c3065.s2);program=@((B06Row random_enemy_status turn_start self Targeted 2 1500 none 8000));kind='effect_chance_bp';values=@(500,1000)},
 @{skill=(B06Skill c3074.s2);program=$gloomy;kind='passive_stat_bp';values=@(500,1000)},
 @{skill=(B06Skill c3075.s2);program=$requiem;kind='passive_stat_bp';values=@(50,100,200)})
$enhanceValid=0;$enhanceInvalid=0
foreach($case in $enhanceCases) {
    foreach($v in $case.values) {Confirm-BattleBatch06Enhancement -Skill $case.skill -Program $case.program -Enhancement ([pscustomobject]@{id='enh.fixture';kind=$case.kind;value=$v});$enhanceValid++}
    foreach($v in @(0,-1,10001,1.5)) {
        $rejected=$false;try{Confirm-BattleBatch06Enhancement -Skill $case.skill -Program $case.program -Enhancement ([pscustomobject]@{id='enh.fixture';kind=$case.kind;value=$v})}catch{$rejected=$true}
        if(-not $rejected){throw "Unsafe B06 enhancement accepted: $($case.kind)/$v."};$enhanceInvalid++
    }
}
foreach($bad in @(@{kind='passive_stat_bp';value=500},@{kind='effect_chance_bp';value=200},@{kind='soul_gain';value=2},@{kind='barrier_bp';value=500},@{kind='healing_and_readiness_bp';value=500})) {
    $rejected=$false;try{Confirm-BattleBatch06Enhancement -Skill (B06Skill c3061.s1) -Program @($damage) -Enhancement ([pscustomobject]@{id='enh.fixture';kind=$bad.kind;value=$bad.value})}catch{$rejected=$true}
    if(-not $rejected){throw "B06 enhancement without its consumer accepted: $($bad.kind)."};$enhanceInvalid++
}
Write-Output ("B06 enhancement bounds passed: {0} valid values, {1} invalid values or consumers." -f $enhanceValid,$enhanceInvalid)
