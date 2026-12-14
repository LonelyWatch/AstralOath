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

function Confirm-BattleOriginalText {

    param([string]$Repo, [object[]]$Messages, [object[]]$Skills, [string[]]$Statuses)



    $original = Get-Content -LiteralPath (Resolve-NamePath -Path (Join-Path $Repo 'Config/BattleText/original-zhs.json')) -Raw -Encoding UTF8 | ConvertFrom-Json

    if ($original.schemaVersion -ne 1 -or $original.locale -cne 'zh-CN') { throw 'Invalid battle original-text source.' }

    $entries = @{}

    $text = @{}

    foreach ($message in $Messages) { $text.Add($message.key, [string]$message.zhCn) }

    $sha = [Security.Cryptography.SHA256]::Create()

    try {

        foreach ($property in $original.entries.PSObject.Properties) {

            $key = $property.Name

            $entries.Add($key, $property.Value)

            if (-not $text.ContainsKey($key)) { throw "Missing original battle text: $key." }

            $bytes = [Text.Encoding]::UTF8.GetBytes(($text[$key] -replace "`r`n", "`n"))

            $hash = [BitConverter]::ToString($sha.ComputeHash($bytes)).Replace('-', '').ToLowerInvariant()

            if ($hash -cne $property.Value.displaySha256) {

                throw "Original battle text has changed: $key. Run Tools/Config/Import-BattleDescriptions.py --sync."

            }

        }

    } finally { $sha.Dispose() }



    $expected = @('battle.inspect.dual_attack.name', 'battle.inspect.dual_attack.description')

    foreach ($skill in $Skills) {

        $expected += $skill.nameKey, $skill.descriptionKey

        if ($skill.soulBurnCost -gt 0) { $expected += "battle.skill.$($skill.id).burn.description" }

        if ($skill.speedUpNameKey) { $expected += $skill.speedUpNameKey, $skill.speedUpDescriptionKey }

    }

    foreach ($status in $Statuses) {

        $prefix = 'battle.status.' + $status.ToLowerInvariant()

        $expected += "$prefix.name", "$prefix.description"

    }

    foreach ($key in $expected) {

        if (-not $entries.ContainsKey($key)) { throw "Missing verified original battle text: $key." }

    }

}



function Confirm-BattleSkillVisibility {

    param([string]$HeroId, [object[]]$Skills, [object[]]$Enhancements = @())

    $public = @($Skills | Where-Object { -not $_.hidden })

    $publicSlots = @($public.slot | Sort-Object)

    if (($publicSlots -join ',') -cne '1,2,3') {

        throw "Public battle skill slots must be S1/S2/S3 exactly once for $HeroId."

    }

    if (@($Skills.slot | Select-Object -Unique).Count -ne $Skills.Count) {

        throw "Duplicate public or hidden battle skill slot for $HeroId."

    }

    foreach ($skill in $Skills) {

        if ($skill.heroId -cne $HeroId -or $skill.id -cne "$HeroId.s$($skill.slot)") {

            throw "Invalid battle skill identity for $HeroId."

        }

        $hiddenShape = ($skill.slot -eq 4 -and $skill.target -ceq 'one_enemy' -and $skill.cooldownTurns -eq 0) -or

            ($HeroId -cin @('c2048','c3095','c2043') -and $skill.slot -eq 4 -and $skill.target -ceq 'all_enemies' -and $skill.cooldownTurns -eq 0) -or

            ($HeroId -ceq 'c1092' -and $skill.slot -in @(5,6) -and $skill.target -ceq 'passive' -and $skill.cooldownTurns -eq 2) -or
            ($skill.id -ceq 'c4001.s6' -and $skill.target -ceq 'one_enemy' -and $skill.cooldownTurns -eq 0) -or
            ($skill.id -cin @('c5071.s6', 'c2053.s7') -and $skill.target -ceq 'all_enemies' -and $skill.cooldownTurns -eq 0) -or
            ($skill.id -ceq 'c4051.s6' -and $skill.target -ceq 'passive' -and $skill.cooldownTurns -eq 1) -or
            ($skill.id -cin @('c1103.s4','c2074.s4','c2082.s4') -and $skill.target -ceq 'one_enemy' -and $skill.cooldownTurns -eq 0) -or
            ($skill.id -ceq 'c2039.s4' -and $skill.target -ceq 'one_enemy' -and $skill.cooldownTurns -eq 0) -or
            ($skill.id -ceq 'c1104.s4' -and $skill.target -ceq 'all_allies' -and $skill.cooldownTurns -eq 0) -or
            ($skill.id -cin @('c5050.s4','c5004.s4','c1112.s4') -and $skill.target -ceq 'all_enemies' -and $skill.cooldownTurns -eq 0) -or
            ($skill.id -ceq 'c1091.s4' -and $skill.target -ceq 'all_allies' -and $skill.cooldownTurns -eq 1) -or
            ($skill.id -ceq 'c2053.s5' -and $skill.target -ceq 'passive' -and $skill.cooldownTurns -eq 2)

        if ($skill.hidden -and (-not $hiddenShape -or $skill.soulBurnCost -ne 0 -or

            @($Enhancements | Where-Object skillId -CEQ $skill.id).Count -gt 0)) {

            throw "Hidden follow-up must be an unselectable fourth skill without cooldown, burn or enhancement: $($skill.id)."

        }

    }

}



# Reviewed effect forms with special operands or timing in the r4262 source.
# Fields are phase, operation, recipient, status, turns, value, chance, condition, bonus status and bonus chance.
$script:BattleSourceForms = @{
    'c1095.s3.2' = 'impact|hit_chance_bonus|self|none|0|2000|10000|none|none|0'
    'c4001.s1.4' = 'after_attack|readiness_if_dispelled|self|none|0|2500|10000|none|none|0'
    'c4001.s1.5' = 'impact|skill_damage_enhancement_bp|self|none|0|1200|10000|none|none|0'
    'c4001.s6.2' = 'impact|inherit_skill_ranks|self|none|0|1|10000|none|none|0'
    'c4001.s6.5' = 'after_attack|readiness_if_dispelled|self|none|0|2500|10000|none|none|0'
    'c4001.s2.1' = 'passive|attack_damage_limit|self|none|0|5000|10000|none|none|0'
    'c4001.s3.2' = 'impact|skill_damage_enhancement_bp|self|none|0|1200|10000|none|none|0'
    'c4001.s3.5' = 'after_attack|trigger_if_selected_buffed|self|none|0|6|10000|caster_skill_awakened|none|0'
    'c5071.s1.2' = 'after_hit|apply_status|targets|Targeted|1|1500|6000|caster_skill_unawakened|none|0'
    'c5071.s1.3' = 'after_hit|apply_status|targets|Targeted|2|1500|6000|caster_skill_awakened|none|0'
    'c5071.s1.4' = 'impact|spend_full_trigger|self|none|0|6|10000|none|none|0'
    'c5071.s3.1' = 'impact|spend_full_trigger|self|none|0|6|10000|none|none|0'
    'c5071.s2.1' = 'passive|surviving_team_damage_reduction|self|none|0|1000|10000|none|none|0'
    'c5071.s2.2' = 'after_team_attacked|focus_response|self|none|1|6|10000|none|none|0'
    'c5071.s6.2' = 'impact|inherit_skill_ranks|self|none|0|2|10000|none|none|0'
    'c2019.s1.2' = 'impact|burn_health_rate_bonus|self|none|0|1200|10000|none|none|0'
    'c2019.s2.1' = 'passive|passive_penetration_resistance_fixed|self|none|0|3000|10000|none|none|0'
    'c2019.s2.2' = 'on_attacked|readiness|self|none|10|1500|10000|caster_has_resource|none|0'
    'c2019.s2.3' = 'on_attacked|attacked_resource_heal|self|none|10|600|10000|caster_has_resource|none|0'
    'c2019.s2.4' = 'after_unit_defeated|war_god_ally_death|self|none|0|3|10000|none|none|0'
    'c2019.s3.2' = 'impact|war_god_penetration|self|none|0|5000|10000|none|none|0'
    'c2019.s3.3' = 'after_attack|revive_random_ally_on_kill|self|none|0|1500|10000|caster_skill_unawakened|none|0'
    'c2019.s3.4' = 'after_attack|revive_random_ally_on_kill|self|none|0|3000|10000|caster_skill_awakened|none|0'
    'c4051.s2.4' = 'passive|allied_effectiveness_aura|allies|none|0|500|10000|none|none|0'
    'c4051.s2.5' = 'damage_guard|damage_reduction|self|none|0|2000|10000|caster_health_at_least_eighty|none|0'
    'c4051.s3.3' = 'after_hit|apply_status|targets|Burn|1|7000|8500|caster_skill_unawakened|none|0'
    'c4051.s3.4' = 'after_hit|apply_status|targets|Burn|2|7000|8500|caster_skill_awakened|none|0'
    'c4051.s3.5' = 'after_hit|apply_status|targets|Burn|1|7000|8500|caster_skill_unawakened|none|0'
    'c4051.s3.6' = 'after_hit|apply_status|targets|Burn|2|7000|8500|caster_skill_awakened|none|0'
    'c4051.s6.1' = 'on_attacked_cleanse_once|cleanse|self|none|0|1|10000|none|none|0'
    'c1089.s1.2' = 'after_attack|force_dual_exclusive|self|none|0|0|10000|none|none|0'
    'c1089.s2.2' = 'after_enemy_non_attack_trigger|trigger_skill|attacker|none|0|4|10000|none|none|0'
    'c1089.s3.1' = 'before_attack|cleanse_all|allies|none|0|99|10000|caster_skill_awakened|none|0'
    'c1089.s3.3' = 'impact|borrow_highest_allied_attack|self|none|0|11000|10000|none|none|0'
    'c1089.s4.1' = 'impact|inherit_skill_ranks|self|none|0|2|10000|none|none|0'
    'c2053.s3.1' = 'impact|cleanse_all|allies|none|0|20|10000|none|none|0'
    'c2053.s5.1' = 'after_enemy_skill_barrier|trigger_skill|self|none|0|7|10000|none|none|0'
    'c2053.s7.1' = 'impact|barrier_conversion|targets|none|0|0|10000|none|none|0'
    'c2053.s7.2' = 'impact|reduce_readiness|targets|none|0|2000|10000|none|none|0'
    'c2053.s7.3' = 'impact|readiness|self|none|0|2000|10000|none|none|0'
    'c3091.s2.2' = 'after_attack|trigger_on_kill_random|self|none|0|4|10000|none|none|0'
    'c3091.s4.2' = 'impact|inherit_skill_ranks|self|none|0|2|10000|none|none|0'
    'c3092.s3.5' = 'after_attack|reset_cooldown|self|none|0|3|10000|awakened_kill|none|0'
    # Conditional triggers, original operands and special target selectors (r4262).
    'c3093.s1.2' = 'impact|weighted_variant|self|none|1|7000|5000|none|none|0'
    'c3093.s1.3' = 'impact|weighted_critical_variant|self|none|2|10000|5000|none|none|0'
    'c3093.s3.2' = 'after_hit|apply_status|targets|Stun|1|0|8500|caster_skill_unawakened|none|0'
    'c3093.s3.3' = 'after_hit|apply_status|targets|Stun|2|0|8500|caster_skill_awakened|none|0'
    'c3094.s2.1' = 'battle_start|opening_max_health|self|none|0|1000|10000|none|none|0'
    'c3094.s2.2' = 'passive|passive_damage_share|self|none|0|3000|10000|none|none|0'
    'c3094.s3.1' = 'impact|cleanse_all|self|none|0|0|10000|none|none|0'
    'c3094.s3.2' = 'impact|caster_health_barrier|self|none|2|2500|10000|none|none|0'
    'c3094.s3.3' = 'impact|apply_status|self|Immunity|2|0|10000|caster_skill_awakened|none|0'
    'c3095.s1.2' = 'after_attack|trigger_skill|self|none|0|4|10000|selected_attack_down_or_burn|none|0'
    'c3095.s2.1' = 'turn_start|apply_status|highest_readiness_enemy|AttackDown|2|5000|8500|none|none|0'
    'c3095.s3.2' = 'after_hit|apply_status|targets|DefenseDown|1|7000|10000|recipient_attack_down_unawakened|none|0'
    'c3095.s3.3' = 'after_hit|apply_status|targets|DefenseDown|2|7000|10000|recipient_attack_down_awakened|none|0'
    'c3095.s4.2' = 'impact|inherit_skill_ranks|self|none|0|1|10000|none|none|0'
    'c2036.s1.2' = 'after_hit|apply_status|targets|Stun|1|0|2000|caster_own_turn_no_burn|none|0'
    'c2036.s1.3' = 'after_hit|apply_status|targets|Stun|1|0|4000|caster_off_turn|none|0'
    'c2036.s1.4' = 'after_hit|apply_status|targets|Stun|1|0|8000|soul_burn|none|0'
    'c2036.s2.1' = 'passive|passive_damage_share|self|none|0|2000|10000|recipient_back_row|none|0'
    'c2036.s2.2' = 'on_back_row_attacked|readiness_fixed|self|none|0|1500|10000|none|none|0'
    'c2036.s2.3' = 'on_back_row_attacked|counterattack|self|none|0|1|3500|none|none|0'
    'c2036.s3.1' = 'impact|cleanse_all|caster_and_targets|none|0|0|10000|none|none|0'
    'c2036.s3.3' = 'impact|apply_status|targets|CriticalResistanceUp|3|5000|10000|awakened_target_offense|none|0'
    'c2036.s3.4' = 'impact|caster_health_barrier|targets|none|3|2000|10000|awakened_target_support|none|0'
    'c1096.s2.4' = 'after_attack|reset_cooldown|self|none|0|2|10000|defeated_target|none|0'
    'c1096.s3.1' = 'before_attack|dispel_all|targets|none|0|0|10000|none|none|0'
    'c1096.s3.3' = 'impact|no_elemental_weakness|self|none|0|1|10000|none|none|0'
    'c1096.s3.4' = 'after_attack|apply_status|targets|Curse|2|6000|10000|recipient_not_elite_or_boss|none|0'
    'c1096.s3.5' = 'after_attack|grant_extra_turn|self|none|0|0|10000|caster_skill_awakened|none|0'
    'c2046.s2.2' = 'impact|suppress_counter|self|none|0|1|10000|none|none|0'
    'c2046.s2.3' = 'after_hit|dispel_all|targets|none|0|2|8500|none|none|0'
    'c2046.s2.4' = 'after_hit|apply_status|targets|Laceration|2|1500|8500|none|none|0'
    'c2046.s2.5' = 'after_attack|grant_extra_turn|self|none|0|0|10000|caster_skill_awakened|none|0'
    'c2046.s3.2' = 'after_hit|max_cooldowns|targets|none|0|0|10000|none|none|0'
    'c2046.s3.3' = 'after_attack|readiness_fixed|allies|none|0|2500|10000|none|none|0'
    'c1091.s1.2' = 'after_attack|cleanse|two_debuffed_allies|none|0|1|10000|no_soul_burn|none|0'
    'c1091.s1.3' = 'after_attack|cleanse_all|allies|none|0|0|10000|soul_burn|none|0'
    'c1091.s2.1' = 'damage_guard|damage_reduction|allies|none|0|2500|10000|all_target_attack|none|0'
    'c1091.s2.2' = 'after_team_aoe|trigger_skill|self|none|2|4|10000|none|none|0'
    'c1091.s3.2' = 'after_attack|cleanse|allies|none|0|1|10000|none|none|0'
    'c1091.s3.4' = 'after_attack|apply_status|allies|EffectResistanceUp|2|5000|10000|caster_skill_awakened|none|0'
    'c1091.s4.1' = 'impact|cleanse|allies|none|0|1|10000|none|none|0'
    'c1091.s4.3' = 'impact|readiness_fixed|self|none|0|3000|10000|none|none|0'
    'c4065.s1.2' = 'impact|targeted_damage_multiplier|self|none|0|3500|10000|none|none|0'
    'c4065.s1.3' = 'impact|hit_chance_bonus|self|none|0|7000|10000|none|none|0'
    'c4065.s1.5' = 'after_attack|readiness_fixed|self|none|0|1500|10000|none|none|0'
    'c4065.s1.6' = 'after_attack|reduce_third_on_mark|self|Targeted|0|1|2500|none|none|0'
    'c4065.s2.1' = 'turn_start|random_enemy_status|self|Targeted|2|1500|8000|none|none|0'
    'c4065.s2.2' = 'battle_start|apply_status|self|Stealth|1|0|10000|none|none|0'
    'c4065.s3.2' = 'impact|hit_chance_bonus|self|none|0|7000|10000|none|none|0'
    'c4065.s3.4' = 'after_hit|apply_status|targets|Stun|1|0|8000|caster_skill_unawakened|none|0'
    'c4065.s3.5' = 'after_hit|apply_status|targets|Stun|2|0|8000|caster_skill_awakened|none|0'
    'c2043.s1.2' = 'after_attack|trigger_skill|self|none|0|4|3500|none|Silence|3500'
    'c2043.s2.1' = 'passive|status_immunity|self|Silence|0|0|10000|none|none|0'
    'c2043.s2.2' = 'passive|readiness_reduction_resistance|self|none|0|8000|10000|none|none|0'
    'c2043.s3.2' = 'after_hit|dispel_all|targets|none|0|2|10000|caster_skill_awakened|none|0'
    'c2043.s4.2' = 'after_hit|reduce_readiness_random|targets|none|50|1500|10000|none|none|0'
    'c1100.s1.4' = 'after_hit|injury|targets|none|0|1000|10000|pvp_minds_eye|none|0'
    'c1100.s1.5' = 'after_attack|trigger_skill|self|none|0|4|10000|caster_minds_eye|none|0'
    'c1100.s2.1' = 'passive|passive_critical_chance_fixed|self|none|0|2000|10000|none|none|0'
    'c1100.s2.2' = 'turn_start|apply_status|self|MindsEye|1|0|7500|none|none|0'
    'c1100.s3.2' = 'after_hit|dispel_all|targets|none|0|0|10000|none|none|0'
    'c1100.s3.3' = 'after_hit|injury|targets|none|0|1000|10000|pvp_minds_eye|none|0'
    'c1100.s3.4' = 'after_attack|apply_status|allies|DefenseUp|2|6000|10000|caster_skill_awakened|none|0'
    'c1100.s3.5' = 'after_attack|readiness_fixed|self|none|0|5000|10000|none|none|0'
    'c1100.s4.2' = 'impact|inherit_skill_ranks|self|none|0|2|10000|none|none|0'
    'c1100.s4.3' = 'after_hit|injury|targets|none|0|1000|10000|pvp_minds_eye|none|0'
    'c1100.s4.4' = 'after_attack|readiness_fixed|self|none|0|1500|10000|none|none|0'
    # Fixed source operands for the eleventh release.
    'c2042.s1.2' = 'impact|ignore_resistance|self|none|0|1|10000|caster_enraged|none|0'
    'c2042.s1.3' = 'after_hit|apply_status|targets|Provoke|1|0|6000|none|none|0'
    'c2042.s1.4' = 'after_attack|reduce_enemy_soul|targets|none|0|4|10000|none|none|0'
    'c2042.s2.1' = 'on_team_debuffed|cleanse|allies|none|0|1|7500|none|none|0'
    'c2042.s2.2' = 'on_team_debuffed|apply_status|self|Rage|1|2000|10000|none|none|0'
    'c2042.s3.2' = 'impact|ignore_resistance|self|none|0|1|10000|caster_enraged|none|0'
    'c2042.s3.3' = 'after_hit|apply_status|targets|Stun|1|0|6500|none|none|0'
    'c2042.s3.4' = 'after_hit|apply_status|targets|DefenseDown|2|7000|6500|caster_skill_awakened|none|0'
    'c2065.s1.2' = 'impact|caster_missing_health_damage_bonus|self|none|0|1500|10000|caster_skill_awakened|none|0'
    'c2065.s1.3' = 'after_hit|apply_status|targets|Bleed|2|4000|3500|none|none|0'
    'c2065.s1.4' = 'after_hit|apply_status|targets|Bleed|2|4000|3500|none|none|0'
    'c2065.s2.1' = 'passive|attack_damage_limit|self|none|0|5100|10000|none|none|0'
    'c2065.s2.2' = 'enemy_turn_end|cleanse|self|none|0|10|10000|caster_health_at_most_seventy|none|0'
    'c2065.s2.3' = 'enemy_turn_end|apply_status|self|Stealth|1|0|10000|caster_health_at_most_seventy|none|0'
    'c2065.s2.4' = 'enemy_turn_end|apply_status|self|Lifesteal|1|3000|10000|caster_health_at_most_seventy|none|0'
    'c2065.s2.5' = 'enemy_turn_end|readiness|self|none|0|2000|10000|caster_health_at_most_seventy|none|0'
    'c2065.s3.2' = 'impact|caster_missing_health_damage_bonus|self|none|0|5000|10000|none|none|0'
    'c2065.s3.3' = 'after_hit|apply_status|targets|Unbuffable|2|0|7500|none|none|0'
    'c2065.s3.4' = 'after_hit|apply_status|targets|Silence|1|0|7500|none|none|0'
    'c4023.s1.2' = 'impact|skill_damage_enhancement_bp|self|none|0|1000|10000|none|none|0'
    'c4023.s1.3' = 'after_hit|apply_status|targets|DefenseDown|2|7000|4000|none|none|0'
    'c4023.s1.4' = 'passive|allied_effectiveness_aura|allies|none|0|500|10000|none|none|0'
    'c4023.s1.5' = 'turn_start|apply_status|self|CriticalChanceUp|1|5000|10000|caster_health_at_least_half|none|0'
    'c4023.s2.2' = 'after_hit|apply_status|targets|DefenseDown|2|7000|7500|team_not_all_wind|none|0'
    'c4023.s2.3' = 'after_hit|apply_status|targets|DefenseDown|2|7000|10000|team_all_wind|none|0'
    'c4023.s2.4' = 'after_attack|readiness_fixed|highest_attack_ally|none|0|3000|10000|team_all_wind|none|0'
    'c4023.s2.5' = 'after_attack|extend_buffs|self|none|0|1|5000|attack_critical_unawakened|none|0'
    'c4023.s2.6' = 'after_attack|extend_buffs|self|none|0|1|10000|attack_critical_after_skill_awakening|none|0'
    'c4023.s3.1' = 'impact|granted_duration_bonus|allies|AttackUp|0|1|1000|none|none|0'
    'c4023.s3.2' = 'impact|apply_status|allies|AttackUp|2|5000|10000|none|none|0'
    'c4023.s3.3' = 'impact|apply_status|allies|EffectivenessUp|2|5000|10000|none|none|0'
    'c4023.s3.4' = 'impact|readiness_fixed|self|none|0|5000|10000|none|none|0'
    'c2009.s1.2' = 'after_attack|apply_status|self|Immunity|1|0|10000|none|none|0'
    'c2009.s2.1' = 'damage_guard|immobilize_immunity|self|none|0|0|10000|none|none|0'
    'c2009.s2.2' = 'damage_guard|damage_reduction|allies|none|0|1500|10000|none|none|0'
    'c2009.s2.3' = 'on_attacked|readiness|self|none|0|1000|10000|none|none|0'
    'c2009.s2.4' = 'after_ally_damaged|readiness_other_ally_attacked|self|none|0|1000|10000|other_ally_attacked|none|0'
    'c2009.s3.2' = 'impact|hit_chance_bonus|self|none|0|10000|10000|soul_burn|none|0'
    'c2009.s3.3' = 'impact|damage_bonus|self|none|0|3500|10000|recipient_dark|none|0'
    'c2009.s3.4' = 'impact|extinction|self|none|0|1|10000|none|none|0'
    'c2009.s3.5' = 'after_attack|lifesteal|self|none|0|3000|10000|caster_skill_awakened|none|0'
    'c2009.s3.6' = 'after_attack|attack_splash|targets|none|0|12000|10000|none|none|0'
    'c1102.s1.2' = 'after_attack|caster_health_barrier|lowest_health_ally|none|2|1000|10000|no_soul_burn|none|0'
    'c1102.s1.3' = 'after_attack|caster_health_barrier|allies|none|2|1000|10000|soul_burn|none|0'
    'c1102.s2.1' = 'after_team_attacked|reaction_team_heal|allies|none|0|500|10000|none|none|0'
    'c1102.s2.2' = 'after_team_attacked|reaction_team_readiness|allies|none|0|500|10000|none|none|0'
    'c1102.s3.1' = 'impact|heal|allies|none|0|0|10000|caster_skill_awakened|none|0'
    'c1102.s3.2' = 'impact|caster_health_barrier|allies|none|2|1500|10000|none|none|0'
    'c1102.s3.3' = 'impact|apply_status|allies|ReviveBuff|2|3000|10000|none|none|0'
    'c2062.s1.2' = 'after_hit|apply_status|targets|DefenseDown|1|7000|6500|no_soul_burn|none|0'
    'c2062.s1.3' = 'after_hit|apply_status|targets|DefenseDown|2|7000|10000|soul_burn|none|0'
    'c2062.s1.4' = 'after_attack|force_dual_exclusive|self|none|0|0|10000|caster_immortal|none|0'
    'c2062.s2.1' = 'passive|block_enemy_revive|enemies|none|0|0|10000|none|none|0'
    'c2062.s2.2' = 'after_unit_defeated|death_target_heal|allies|none|0|1600|10000|none|none|0'
    'c2062.s3.1' = 'impact|cleanse|allies|none|0|2|10000|none|none|0'
    'c2062.s3.2' = 'impact|apply_status|self|Immortality|2|0|10000|none|none|0'
    'c2062.s3.3' = 'impact|apply_status|other_allies|AttackUp|2|5000|10000|none|none|0'
    'c2062.s3.4' = 'impact|apply_status|other_allies|SpeedUp|2|3000|10000|caster_skill_awakened|none|0'
    'c5001.s1.2' = 'impact|skill_damage_enhancement_bp|self|none|0|1000|10000|none|none|0'
    'c5001.s1.3' = 'after_hit|dispel|targets|none|0|1|7500|caster_skill_awakened|none|0'
    'c5001.s1.4' = 'after_attack|readiness_fixed|self|none|0|1000|10000|none|none|0'
    'c5001.s1.5' = 'passive|allied_resistance_aura|allies|none|0|500|10000|none|none|0'
    'c5001.s1.6' = 'on_back_row_attacked|back_row_barrier_once|targets|none|3|4000|10000|recipient_health_at_most_half|none|0'
    'c5001.s2.2' = 'after_hit|apply_status|targets|DefenseDown|1|7000|8500|none|none|0'
    'c5001.s2.3' = 'after_attack|apply_status|self|Immunity|2|0|10000|none|none|0'
    'c5001.s2.4' = 'after_attack|apply_status|highest_attack_other_ally|Immunity|2|0|10000|none|none|0'
    'c5001.s2.5' = 'after_attack|dual_attack|targets|none|0|0|10000|none|none|0'
    'c5001.s3.2' = 'after_attack|apply_status|allies|DefenseUp|2|6000|10000|none|none|0'
    'c5001.s3.3' = 'after_attack|heal_target_health_fixed|self|none|0|3000|10000|none|none|0'
    'c5001.s3.4' = 'after_attack|readiness_fixed|self|none|0|2000|10000|none|none|0'
    'c1105.s1.2' = 'after_hit|apply_status|targets|Unbuffable|1|0|6500|none|none|0'
    'c1105.s2.2' = 'impact|damage_bonus_per_debuff|self|none|0|2000|10000|none|none|0'
    'c1105.s2.3' = 'after_attack|apply_status|allies|AttackUp|2|5000|10000|none|none|0'
    'c1105.s2.4' = 'after_attack|apply_status|enemies|DefenseDown|2|7000|10000|selected_started_asleep|none|0'
    'c1105.s3.1' = 'before_attack|dispel|targets|none|0|2|10000|none|none|0'
    'c1105.s3.3' = 'after_hit|apply_status|targets|Sleep|2|0|7500|none|none|0'
    'c1105.s3.4' = 'after_hit|apply_status|targets|DefenseDown|2|7000|7500|caster_skill_awakened|none|0'
    'c1105.s3.5' = 'after_attack|grant_extra_turn|self|none|0|0|10000|none|none|0'
    'c2039.s1.2' = 'impact|health_rate_bonus|self|none|0|300|10000|caster_skill_awakened|none|0'
    'c2039.s1.3' = 'after_hit|dispel|targets|none|0|1|10000|none|none|0'
    'c2039.s1.4' = 'after_attack|trigger_if_dispelled|self|none|0|4|10000|none|none|0'
    'c2039.s2.1' = 'passive|normal_hit_only|self|none|0|1|10000|none|none|0'
    'c2039.s2.2' = 'passive|defense_penetration|self|none|0|10000|10000|none|none|0'
    'c2039.s2.3' = 'after_ally_defeated|caster_health_barrier|allies|none|2|3000|10000|none|none|0'
    'c2039.s2.4' = 'after_ally_defeated|apply_status|allies|Immunity|2|0|10000|none|none|0'
    'c2039.s2.5' = 'after_ally_defeated|apply_status|self|BloodAura|2|3000|10000|none|none|0'
    'c2039.s3.1' = 'before_attack|dispel_all|targets|none|0|20|10000|none|none|0'
    'c2039.s3.3' = 'impact|damage_bonus|self|none|0|10000|10000|caster_blood_aura|none|0'
    'c2039.s3.4' = 'after_attack|revive_all_on_kill|dead_allies|Immortality|1|0|10000|defeated_target|none|0'
    'c2039.s4.2' = 'after_attack|heal|allies|none|0|0|10000|none|none|0'
    'c1090.s1.2' = 'after_attack|cleanse|random_ally|none|0|1|10000|none|none|0'
    'c1090.s2.1' = 'impact|heal_target_health|allies|none|0|2000|10000|caster_skill_awakened|none|0'
    'c1090.s2.2' = 'impact|target_health_barrier|allies|none|2|1000|10000|none|none|0'
    'c1090.s3.1' = 'impact|cleanse|allies|none|0|99|10000|none|none|0'
    'c1090.s3.2' = 'impact|apply_status|allies|Immunity|2|0|10000|none|none|0'
    'c1090.s3.3' = 'impact|burn_healing_rate_bonus|self|none|0|1000|10000|none|none|0'
    'c1090.s3.4' = 'impact|heal_target_health|allies|none|0|1500|10000|none|none|0'
    # Fixed source operands for the twelfth release.
    'c1107.s1.2' = 'after_attack|cleanse|random_ally|none|0|1|10000|no_soul_burn|none|0'
    'c1107.s1.3' = 'after_attack|cleanse|allies|none|0|1|10000|soul_burn|none|0'
    'c1107.s2.1' = 'turn_end|heal_lowest_by_caster|lowest_health_ally|none|0|1000|10000|none|none|0'
    'c1107.s3.1' = 'impact|apply_status|allies|AttackUp|3|5000|10000|caster_skill_awakened|none|0'
    'c1107.s3.2' = 'impact|caster_health_barrier|allies|none|3|1400|10000|none|none|0'
    'c1107.s3.3' = 'impact|apply_status|self|SpeedUp|2|3000|10000|none|none|0'
    'c3026.s1.2' = 'impact|target_health_rate_bonus|self|none|0|300|10000|none|none|0'
    'c3026.s1.3' = 'after_hit|apply_status|targets|AttackDown|2|5000|5000|none|none|0'
    'c3026.s2.2' = 'after_attack|lifesteal|self|none|0|2000|10000|none|none|0'
    'c3026.s2.3' = 'after_attack|reset_cooldown|self|none|0|2|10000|awakened_kill|none|0'
    'c3026.s3.2' = 'impact|target_health_rate_bonus|self|none|0|400|10000|none|none|0'
    'c3026.s3.3' = 'after_hit|apply_status|targets|DefenseDown|2|7000|10000|none|none|0'
    'c3026.s3.4' = 'after_attack|apply_status|self|Immunity|2|0|10000|attack_critical|none|0'
    'c1103.s1.2' = 'after_attack|apply_status|self|Stealth|1|0|10000|none|none|0'
    'c1103.s2.1' = 'battle_start|initial_status|self|Stealth|2|0|10000|none|none|0'
    'c1103.s2.2' = 'after_enemy_non_attack_trigger|trigger_random_skill|self|none|0|4|10000|none|none|0'
    'c1103.s3.2' = 'impact|ignore_damage_share|self|none|0|1|10000|recipient_not_elite_or_boss|none|0'
    'c1103.s3.3' = 'after_attack|apply_status|self|EvasionUp|2|5000|10000|none|none|0'
    'c1103.s3.4' = 'after_attack|apply_status|self|Barrier|2|0|10000|none|none|0'
    'c1103.s3.5' = 'after_attack|lifesteal|self|none|0|2000|10000|caster_skill_awakened|none|0'
    'c1103.s4.2' = 'impact|inherit_skill_ranks|self|none|0|2|10000|none|none|0'
    'c1103.s4.3' = 'impact|no_elemental_weakness|self|none|0|1|10000|none|none|0'
    'c1103.s4.4' = 'after_attack|readiness|self|none|0|3000|10000|none|none|0'
    'c2074.s1.2' = 'after_hit|apply_status|targets|HitChanceDown|1|5000|6000|none|none|0'
    'c2074.s2.1' = 'passive|passive_evasion|self|none|0|3500|10000|none|none|0'
    'c2074.s2.2' = 'on_attacked|resource_on_evasion|self|none|0|1|10000|none|none|0'
    'c2074.s2.3' = 'on_attacked|trigger_full_resource|self|none|0|4|10000|none|none|0'
    'c2074.s2.4' = 'after_caster_attack|trigger_full_resource|self|none|0|4|10000|none|none|0'
    'c2074.s3.1' = 'before_attack|apply_status|self|AttackUp|3|5000|10000|caster_skill_awakened|none|0'
    'c2074.s3.3' = 'after_attack|readiness|self|none|0|5000|10000|none|none|0'
    'c2074.s4.1' = 'before_attack|apply_status|self|AttackUp|3|5000|10000|caster_skill_awakened|none|0'
    'c2074.s4.3' = 'after_attack|readiness|self|none|0|5000|10000|none|none|0'
    'c2074.s4.4' = 'impact|inherit_skill_ranks|self|none|0|3|10000|none|none|0'
    'c5016.s1.2' = 'impact|off_turn_single|self|none|0|1|10000|none|none|0'
    'c5016.s1.3' = 'impact|presentation_from_slot|self|none|0|2|10000|caster_own_turn|none|0'
    'c5016.s1.4' = 'impact|no_elemental_weakness|self|none|0|1|10000|caster_own_turn|none|0'
    'c5016.s1.5' = 'after_hit|apply_status|targets|Burn|1|7000|8500|none|none|0'
    'c5016.s2.1' = 'passive|team_readiness_reduction_resistance|allies|none|0|3000|10000|none|none|0'
    'c5016.s2.2' = 'passive|passive_evasion_fixed|self|none|0|3500|10000|none|none|0'
    'c5016.s2.3' = 'passive|evasion_above_half|self|none|0|3500|10000|none|none|0'
    'c5016.s3.1' = 'before_attack|cleanse|allies|none|0|2|10000|none|none|0'
    'c5016.s3.3' = 'after_attack|apply_status|allies|AttackUp|2|5000|10000|none|none|0'
    'c5016.s3.4' = 'after_attack|readiness|allies|none|0|2500|10000|caster_skill_awakened|none|0'
    'c2024.s1.2' = 'after_hit|apply_status|targets|DefenseDown|1|7000|6500|none|none|0'
    'c2024.s1.3' = 'after_hit|attacker_scaled_damage|targets|none|0|3000|10000|target_hit_landed|none|0'
    'c2024.s2.1' = 'passive|passive_hit_chance|self|none|0|3500|10000|none|none|0'
    'c2024.s2.2' = 'passive|block_all_revive|self|none|0|0|10000|none|none|0'
    'c2024.s2.3' = 'on_lethal_damage|life_floor|self|none|0|100|10000|none|none|0'
    'c2024.s2.4' = 'on_lethal_damage|apply_status|self|Immortality|1|0|10000|none|none|0'
    'c2024.s3.2' = 'after_hit|dispel_all|targets|none|0|0|10000|none|none|0'
    'c2024.s3.3' = 'after_hit|apply_status|targets|Unbuffable|2|0|7500|caster_skill_not_awakened|none|0'
    'c2024.s3.4' = 'after_hit|apply_status|targets|DefenseDown|2|7000|5000|caster_skill_awakened|none|0'
    'c2024.s3.5' = 'after_hit|apply_status_fixed_chance|targets|Unbuffable|2|0|7500|caster_skill_awakened|none|0'
    'c2024.s3.6' = 'after_hit|attacker_scaled_damage|targets|none|0|3000|10000|target_hit_landed|none|0'
    'c4073.s1.2' = 'after_hit|apply_status|targets|HitChanceDown|2|5000|4000|none|none|0'
    'c4073.s1.3' = 'passive|allied_effectiveness_aura|allies|none|0|500|10000|none|none|0'
    'c4073.s1.4' = 'damage_guard|chance_damage_reduction|self|none|0|3000|2000|none|none|0'
    'c4073.s2.2' = 'after_hit|apply_status|targets|Sleep|1|0|6500|none|none|0'
    'c4073.s2.3' = 'after_hit|extend_sleep|targets|Sleep|1|0|2000|none|none|0'
    'c4073.s2.4' = 'after_hit|apply_status_fixed_chance|targets|SpeedDown|2|3000|8000|none|none|0'
    'c4073.s2.5' = 'after_attack|readiness|self|none|0|3000|10000|none|none|0'
    'c4073.s2.6' = 'after_attack|readiness_per_status_applied|self|Sleep|0|1000|10000|none|none|0'
    'c4073.s3.2' = 'after_hit|apply_status|targets|Stun|1|0|10000|none|none|0'
    'c4073.s3.3' = 'after_hit|apply_status|targets|DefenseDown|2|7000|10000|recipient_started_asleep|none|0'
    'c4073.s3.4' = 'after_attack|target_max_health_damage|targets|none|0|1500|10000|recipient_started_asleep_unawakened|none|0'
    'c4073.s3.5' = 'after_attack|target_max_health_damage|targets|none|0|3000|10000|recipient_started_asleep_awakened|none|0'
    'c4073.s3.6' = 'after_attack|reduce_second_cooldown_roll|self|none|0|1|3000|none|none|0'
    'c1101.s1.2' = 'after_attack|readiness|self|none|0|1500|10000|none|none|0'
    'c1101.s1.3' = 'after_attack|resource_gain|self|none|0|1|10000|attack_critical|none|0'
    'c1101.s2.2' = 'impact|health_rate_bonus|self|none|0|400|10000|resource_full|none|0'
    'c1101.s2.3' = 'after_attack|resource_spend_all|self|none|0|0|10000|resource_full|none|0'
    'c1101.s2.4' = 'after_attack|reset_cooldown|self|none|0|2|10000|resource_full|none|0'
    'c1101.s2.5' = 'after_attack|lifesteal|self|none|0|2000|10000|none|none|0'
    'c1101.s3.2' = 'after_attack|apply_status|allies|CriticalResistanceUp|2|5000|10000|none|none|0'
    'c1101.s3.3' = 'after_attack|apply_status|self|Immunity|2|0|10000|caster_skill_awakened|none|0'
    'c1101.s3.4' = 'on_other_ally_attacked|counter_while_cooling|self|none|0|0|2000|none|none|0'
    'c2070.s1.2' = 'after_attack|apply_status|self|SpeedUp|1|3000|10000|none|none|0'
    'c2070.s2.1' = 'on_attacked|third_cooldown_response|self|none|0|1|10000|none|none|0'
    'c2070.s2.2' = 'on_attacked|team_barrier_on_area|allies|none|2|1400|10000|none|none|0'
    'c2070.s3.2' = 'impact|normal_hit_only|self|none|0|1|10000|none|none|0'
    'c2070.s3.3' = 'after_attack|stack_skill_damage|self|SkillDamageMomentum|3|2000|10000|none|none|0'
    'c2070.s3.4' = 'after_attack|apply_status|allies|Immunity|2|0|10000|caster_skill_awakened|none|0'
    'c2070.s3.5' = 'after_attack|reduce_cooldown|allies|none|0|1|10000|none|none|0'
    'c1109.s1.2' = 'after_attack|readiness|self|none|0|1000|10000|selected_started_buffed|none|0'
    'c1109.s1.3' = 'after_attack|readiness|self|none|0|1000|10000|none|none|0'
    'c1109.s1.4' = 'after_attack|resource_gain|self|none|0|20|10000|selected_started_buffed|none|0'
    'c1109.s2.1' = 'battle_start|initial_status|self|Stealth|1|0|10000|none|none|0'
    'c1109.s2.2' = 'turn_start|resource_per_enemy_buff|self|none|0|10|10000|none|none|0'
    'c1109.s2.3' = 'turn_start|reset_cooldown|self|none|0|3|10000|resource_full|none|0'
    'c1109.s2.4' = 'after_caster_attack|stack_attack_momentum|self|AttackMomentum|3|1500|10000|none|none|0'
    'c1109.s3.2' = 'impact|presentation_from_slot|self|none|0|2|10000|resource_not_full|none|0'
    'c1109.s3.3' = 'impact|defense_penetration|self|none|0|5000|10000|resource_full|none|0'
    'c1109.s3.4' = 'impact|suppress_counter|self|none|0|1|10000|caster_skill_awakened|none|0'
    'c1109.s3.5' = 'after_attack|apply_status|self|Barrier|2|0|10000|none|none|0'
    'c1109.s3.6' = 'after_attack|readiness|allies|none|0|2500|10000|none|none|0'
    'c1109.s3.7' = 'after_attack|resource_spend_all|self|none|0|0|10000|resource_full|none|0'
    # Fixed source operands for the thirteenth release.
    'c3101.s1.2' = 'impact|burn_effect_chance_bonus|self|none|0|6500|10000|none|none|0'
    'c3101.s1.3' = 'after_hit|apply_status|targets|Targeted|2|1500|3500|none|none|0'
    'c3101.s2.2' = 'after_hit|apply_status|targets|HitChanceDown|1|5000|7500|none|none|0'
    'c3101.s2.3' = 'after_hit|apply_status|targets|AttackDown|1|5000|7500|none|none|0'
    'c3101.s3.1' = 'impact|apply_status|allies|SpeedUp|2|3000|10000|none|none|0'
    'c3101.s3.2' = 'impact|apply_status|allies|EffectivenessUp|2|5000|10000|caster_skill_awakened|none|0'
    'c3102.s1.2' = 'after_hit|dispel|targets|none|0|1|5000|none|none|0'
    'c3102.s2.1' = 'impact|apply_status|allies|AttackUp|2|5000|10000|none|none|0'
    'c3102.s2.2' = 'impact|grant_extra_turn|self|none|0|0|10000|none|none|0'
    'c3102.s3.2' = 'after_hit|dispel|targets|none|0|1|7500|none|none|0'
    'c3102.s3.3' = 'after_hit|apply_status_fixed_chance|targets|HitChanceDown|2|5000|7500|none|none|0'
    'c3102.s3.4' = 'after_attack|apply_status|self|SkillNullifier|1|1|10000|caster_skill_awakened|none|0'
    'c3103.s1.2' = 'after_hit|apply_status|targets|DefenseDown|2|7000|3500|none|none|0'
    'c3103.s2.2' = 'impact|hit_chance_bonus|self|none|0|5000|10000|none|none|0'
    'c3103.s2.3' = 'impact|extinction|self|none|0|1|10000|none|none|0'
    'c3103.s2.4' = 'after_attack|apply_status|self|Torrent|1|7000|10000|defeated_target|none|0'
    'c3103.s3.1' = 'impact|apply_status|self|GreaterAttackUp|2|7500|10000|none|none|0'
    'c3103.s3.2' = 'impact|apply_status|self|HitChanceUp|2|5000|10000|none|none|0'
    'c3103.s3.3' = 'after_attack|grant_extra_turn|self|none|0|0|10000|caster_skill_awakened|none|0'
    'c3104.s1.2' = 'after_attack|barrier_lowest_other_by_caster|self|Barrier|2|800|10000|none|none|0'
    'c3104.s2.1' = 'impact|heal|targets|none|0|0|10000|none|none|0'
    'c3104.s2.2' = 'impact|cleanse|targets|none|0|2|10000|caster_skill_awakened|none|0'
    'c3104.s3.1' = 'impact|apply_status|targets|Immunity|2|0|10000|none|none|0'
    'c3104.s3.2' = 'impact|heal|targets|none|0|0|10000|none|none|0'
    'c3105.s1.2' = 'after_hit|apply_status|targets|DefenseDown|1|7000|5000|no_soul_burn|none|0'
    'c3105.s1.3' = 'after_hit|apply_status|targets|DefenseDown|2|7000|10000|soul_burn|none|0'
    'c3105.s2.1' = 'turn_end|readiness|highest_attack_other_ally|none|0|1500|10000|none|none|0'
    'c3105.s2.2' = 'turn_end|cleanse_debuffed_ally_group|allies|none|0|1|10000|caster_skill_awakened|none|0'
    'c3105.s3.2' = 'after_attack|heal_target_health|allies|none|0|1400|10000|none|none|0'
    'c3105.s3.3' = 'after_attack|apply_status|allies|AttackUp|2|5000|10000|none|none|0'
    'c3105.s3.4' = 'after_attack|apply_status|allies|SpeedUp|2|3000|10000|none|none|0'
    'c1108.s1.2' = 'after_hit|apply_status|targets|DefenseDown|2|7000|3500|none|none|0'
    'c1108.s2.2' = 'impact|max_health_gap_cap|self|none|0|3000|10000|none|none|0'
    'c1108.s2.3' = 'after_attack|readiness_per_health_gap_ppm|self|none|0|49|10000|none|none|0'
    'c1108.s2.4' = 'after_attack|apply_status|self|Immunity|1|0|10000|caster_skill_awakened|none|0'
    'c1108.s3.2' = 'impact|damage_per_health_gap|self|none|0|1|10000|none|none|0'
    'c1108.s3.3' = 'impact|max_health_gap_cap|self|none|0|7000|10000|none|none|0'
    'c1108.s3.4' = 'after_attack|apply_status|self|Counter|2|10000|10000|none|none|0'
    'c1108.s3.5' = 'after_attack|caster_attack_barrier|self|none|2|12000|10000|none|none|0'
    'c1108.s3.6' = 'after_attack|extend_buffs|self|none|0|1|10000|defeated_target|none|0'
    'c1108.s3.7' = 'after_attack|grant_extra_turn|self|none|0|0|10000|defeated_target|none|0'
    'c2082.s1.2' = 'impact|ignore_damage_share|self|none|0|1|10000|recipient_not_elite_or_boss|none|0'
    'c2082.s1.3' = 'after_attack|trigger_same_target|self|none|0|4|4000|none|none|0'
    'c2082.s2.1' = 'impact|readiness|allies|none|0|1500|10000|none|none|0'
    'c2082.s2.2' = 'impact|apply_status|self|SpeedUp|2|3000|10000|caster_skill_awakened|none|0'
    'c2082.s2.3' = 'after_attack|grant_extra_turn|self|none|0|0|10000|none|none|0'
    'c2082.s3.1' = 'before_attack|apply_status|self|AttackUp|3|5000|10000|none|none|0'
    'c2082.s3.3' = 'impact|extinction|self|none|0|1|10000|none|none|0'
    'c2082.s3.4' = 'impact|speed_advantage_penetration|self|none|0|25|10000|none|none|0'
    'c2082.s3.5' = 'after_attack|apply_status|self|Stealth|2|0|10000|none|none|0'
    'c2082.s3.6' = 'after_attack|apply_status|self|Barrier|2|0|10000|none|none|0'
    'c2082.s3.7' = 'after_attack|reduce_cooldown|self|none|0|2|10000|soul_burn|none|0'
    'c2082.s4.2' = 'impact|ignore_damage_share|self|none|0|1|10000|recipient_not_elite_or_boss|none|0'
    'c2082.s4.3' = 'impact|inherit_skill_ranks|self|none|0|1|10000|none|none|0'
    'c4044.s1.2' = 'after_hit|apply_status|targets|HitChanceDown|1|5000|5500|none|none|0'
    'c4044.s1.3' = 'after_attack|readiness|self|none|0|500|10000|none|none|0'
    'c4044.s1.4' = 'passive|allied_resistance_aura|allies|none|0|500|10000|none|none|0'
    'c4044.s1.5' = 'damage_guard|dark_critical_reduction|self|none|0|3000|10000|none|none|0'
    'c4044.s1.6' = 'on_attacked|team_heal_after_dark|allies|none|0|200|10000|none|none|0'
    'c4044.s1.7' = 'on_attacked|team_defense_after_dark|allies|DefenseUp|1|6000|1000|none|none|0'
    'c4044.s2.1' = 'impact|apply_status|targets|ContinuousHealing|2|1500|10000|none|none|0'
    'c4044.s2.2' = 'impact|heal_target_health|targets|none|0|1500|10000|none|none|0'
    'c4044.s2.3' = 'impact|apply_status|targets|DefenseUp|2|6000|10000|none|none|0'
    'c4044.s3.1' = 'impact|cleanse|targets|none|0|2|10000|none|none|0'
    'c4044.s3.2' = 'impact|heal_target_health|targets|none|0|5000|10000|none|none|0'
    'c4044.s3.3' = 'impact|readiness|targets|none|0|3500|10000|caster_skill_not_awakened|none|0'
    'c4044.s3.4' = 'impact|readiness|targets|none|0|5000|10000|caster_skill_awakened|none|0'
    'c1110.s1.2' = 'after_hit|apply_status|targets|DefenseDown|1|7000|5000|none|none|0'
    'c1110.s2.1' = 'impact|apply_status|targets|AttackUp|2|5000|10000|none|none|0'
    'c1110.s2.2' = 'impact|apply_status|targets|CriticalDamageUp|2|7000|10000|none|none|0'
    'c1110.s2.3' = 'impact|readiness|targets|none|0|3000|10000|none|none|0'
    'c1110.s3.1' = 'impact|extend_cooldown_once|targets|none|0|1|10000|caster_skill_awakened|none|0'
    'c1110.s3.2' = 'impact|apply_status|targets|DefenseDown|2|7000|10000|none|none|0'
    'c1110.s3.3' = 'impact|reduce_readiness|targets|none|0|1500|10000|none|none|0'
    'c2072.s1.2' = 'after_attack|heal_caster_attack|lowest_health_ally|none|0|3000|10000|none|none|0'
    'c2072.s2.1' = 'before_attack|apply_status|self|AttackUp|2|5000|10000|none|none|0'
    'c2072.s2.3' = 'impact|damage_bonus|self|none|0|20000|10000|recipient_started_shielded|none|0'
    'c2072.s2.4' = 'after_attack|grant_extra_turn|self|none|0|0|10000|defeated_target|none|0'
    'c2072.s3.2' = 'impact|ignore_resistance|self|none|0|1|10000|recipient_started_shielded|none|0'
    'c2072.s3.3' = 'after_hit|shorten_buffs|targets|none|0|1|7500|none|none|0'
    'c2072.s3.4' = 'after_hit|reduce_readiness_fixed_chance|targets|none|0|3000|7500|caster_skill_awakened|none|0'
    'c2072.s3.5' = 'after_attack|apply_status|allies|AttackUp|2|5000|10000|none|none|0'
    # Fixed source operands for the fourteenth release.
    'c1104.s1.2' = 'impact|health_rate_bonus|self|none|0|1000|10000|caster_skill_awakened|none|0'
    'c1104.s1.3' = 'impact|ignore_resistance|self|none|0|1|10000|recipient_lower_max_health|none|0'
    'c1104.s1.4' = 'impact|burn_effect_chance_bonus|self|none|0|6000|10000|none|none|0'
    'c1104.s1.5' = 'after_hit|apply_status|targets|DefenseDown|2|7000|4000|none|none|0'
    'c1104.s2.1' = 'damage_guard|immobilize_immunity|self|none|0|1|10000|none|none|0'
    'c1104.s2.2' = 'passive|suppress_other_hero_counters|self|none|0|1|10000|none|none|0'
    'c1104.s2.3' = 'on_ally_attacked|counter_any_ally|self|none|0|1|2000|none|none|0'
    'c1104.s2.4' = 'after_counter|trigger_hidden|self|none|0|4|10000|none|none|0'
    'c1104.s3.2' = 'impact|health_rate_bonus|self|none|0|1500|10000|none|none|0'
    'c1104.s3.3' = 'impact|highest_health_penetration|self|none|0|7000|10000|none|none|0'
    'c1104.s3.4' = 'impact|ignore_resistance|self|none|0|1|10000|recipient_lower_max_health|none|0'
    'c1104.s3.5' = 'after_hit|apply_status|targets|Fear|2|0|10000|none|none|0'
    'c1104.s3.6' = 'after_attack|heal|self|none|0|0|10000|none|none|0'
    'c1104.s4.1' = 'impact|inherit_skill_ranks|self|none|0|2|10000|none|none|0'
    'c1104.s4.2' = 'impact|caster_health_barrier|allies|none|2|1200|10000|none|none|0'
    'c1104.s4.3' = 'impact|apply_status|self|SpeedUp|2|3000|10000|none|none|0'
    'c5050.s1.2' = 'after_hit|apply_status|targets|RedirectedProvoke|1|0|6000|none|none|0'
    'c5050.s2.1' = 'on_ally_attacked|trigger_taunted_attack|self|none|0|4|10000|none|none|0'
    'c5050.s3.2' = 'after_hit|dispel|targets|none|0|1|10000|caster_skill_awakened|none|0'
    'c5050.s3.3' = 'after_hit|apply_status|targets|Unbuffable|2|0|10000|none|none|0'
    'c5050.s3.4' = 'after_hit|apply_status|targets|RedirectedProvoke|1|0|10000|none|none|0'
    'c5050.s4.2' = 'impact|inherit_skill_ranks|self|none|0|2|10000|none|none|0'
    'c5050.s4.3' = 'after_attack|random_statuses|targets|none|0|1|10000|none|none|0'
    'c5050.s4.4' = 'after_attack|random_status_option|targets|Silence|1|0|10000|none|none|0'
    'c5050.s4.5' = 'after_attack|random_status_option|targets|DefenseDown|1|7000|10000|none|none|0'
    'c5050.s4.6' = 'after_attack|random_status_option|targets|SpeedDown|1|3000|10000|none|none|0'
    'c5050.s4.7' = 'after_attack|target_max_health_damage|targets|none|0|1500|10000|recipient_taunted|none|0'
    'c4071.s1.2' = 'impact|damage_bonus|self|none|0|1000|10000|recipient_started_unbuffed|none|0'
    'c4071.s1.3' = 'after_hit|apply_status|targets|Unhealable|1|0|6000|none|none|0'
    'c4071.s1.4' = 'after_attack|lifesteal|self|none|0|2500|10000|none|none|0'
    'c4071.s1.5' = 'after_attack|readiness|self|none|0|500|10000|none|none|0'
    'c4071.s2.2' = 'impact|damage_bonus|self|none|0|1000|10000|recipient_started_unbuffed|none|0'
    'c4071.s2.3' = 'after_hit|reduce_readiness|targets|none|0|4000|10000|none|none|0'
    'c4071.s2.4' = 'after_hit|apply_status|targets|SpeedDown|2|3000|10000|caster_skill_awakened|none|0'
    'c4071.s2.5' = 'after_attack|apply_status|self|SpeedUp|2|3000|10000|caster_skill_awakened|none|0'
    'c4071.s3.1' = 'before_attack|apply_status|self|EffectivenessUp|2|5000|10000|caster_health_at_least_half|none|0'
    'c4071.s3.3' = 'impact|damage_bonus|self|none|0|1000|10000|recipient_started_unbuffed|none|0'
    'c4071.s3.4' = 'after_hit|dispel|targets|none|0|10|10000|none|none|0'
    'c4071.s3.5' = 'after_hit|apply_status|targets|Unbuffable|2|0|10000|none|none|0'
    'c4071.s3.6' = 'after_attack|readiness_if_dispelled|highest_attack_other_ally|none|0|2000|10000|none|none|0'
    'c4071.s3.7' = 'after_attack|apply_status|self|GreaterAttackUp|2|7500|500|none|none|0'
    'c4071.s3.8' = 'after_attack|apply_status|self|AttackUp|2|5000|10000|none|none|0'
    'c4071.s3.9' = 'after_attack|apply_status|self|DefenseUp|2|6000|10000|none|none|0'
    'c4071.s3.10' = 'after_attack|readiness_if_dispelled|self|none|0|2000|10000|none|none|0'
    'c5004.s1.1' = 'before_attack|apply_status|targets|Seal|2|0|7500|none|none|0'
    'c5004.s1.3' = 'after_attack|trigger_on_sealed_basic|self|none|0|4|10000|none|none|0'
    'c5004.s2.1' = 'damage_guard|critical_damage_reduction|self|none|0|2000|10000|none|none|0'
    'c5004.s3.2' = 'impact|suppress_counter|self|none|0|1|10000|caster_skill_awakened|none|0'
    'c5004.s3.3' = 'after_hit|apply_status|targets|DefenseDown|2|7000|5500|none|none|0'
    'c5004.s3.4' = 'after_hit|apply_status|targets|Burn|2|8500|7500|none|none|0'
    'c5004.s3.5' = 'after_hit|apply_status|targets|Burn|2|8500|7500|none|none|0'
    'c5004.s3.6' = 'after_attack|grant_extra_turn|self|none|0|0|10000|none|none|0'
    'c5004.s4.2' = 'after_hit|attacker_scaled_damage|targets|none|0|4000|10000|target_hit_landed|none|0'
    'c5004.s4.3' = 'after_attack|readiness|self|none|0|2500|10000|none|none|0'
    'c1112.s1.2' = 'after_hit|apply_status|targets|Stun|1|0|2500|none|none|0'
    'c1112.s2.1' = 'passive|enemy_readiness_gain_reduction|self|none|0|5000|10000|none|none|0'
    'c1112.s2.2' = 'after_enemy_non_attack_trigger|trigger_area_response|self|none|0|4|10000|none|none|0'
    'c1112.s3.2' = 'after_hit|apply_status|targets|HitChanceDown|2|5000|7500|caster_skill_awakened|none|0'
    'c1112.s3.3' = 'after_hit|apply_status|targets|Unbuffable|2|0|7500|caster_skill_not_awakened|none|0'
    'c1112.s3.4' = 'after_hit|apply_status_fixed_chance|targets|Unbuffable|2|0|7500|caster_skill_awakened|none|0'
    'c1112.s4.2' = 'impact|inherit_skill_ranks|self|none|0|2|10000|none|none|0'
    'c1112.s4.3' = 'after_hit|shorten_buffs|targets|none|0|1|10000|none|none|0'
    'c1112.s4.4' = 'after_attack|readiness|self|none|0|3000|10000|none|none|0'
}
function Confirm-BattleSourceEffect {
    param($Skill, $Effect, [int]$Order)

    $key = "$($Skill.id).$Order"
    if (-not $script:BattleSourceForms.ContainsKey($key)) { return $false }
    foreach ($field in @('order','turns','value','chanceBp','chanceBonusBp')) {
        if ($Effect.$field -isnot [int] -and $Effect.$field -isnot [long]) { throw "Invalid integer $field on $key." }
    }
    $signature = @($Effect.phase, $Effect.operation, $Effect.recipient, $Effect.status, $Effect.turns,
        $Effect.value, $Effect.chanceBp, $Effect.condition, $Effect.chanceBonusStatus, $Effect.chanceBonusBp) -join '|'
    if ($Effect.id -cne $key -or $Effect.skillId -cne $Skill.id -or $Effect.order -ne $Order -or
        $signature -cne $script:BattleSourceForms[$key]) { throw "Invalid fixed source operands for $key." }
    return $true
}

function Confirm-BattleBatch08Effect {

    param($Skill, $Effect)

    $op=[string]$Effect.operation; $phase=[string]$Effect.phase; $to=[string]$Effect.recipient

    $condition=[string]$Effect.condition; $status=[string]$Effect.status; $n=[int]$Effect.value

    $turns=[int]$Effect.turns; $chance=[int]$Effect.chanceBp; $id=[string]$Skill.id

    $newOps=@('forced_miss','suppress_dual','romantic_cancel','opening_attack_from_effectiveness','steal_buff_team',

        'apply_status_on_miss','apply_status_unresistable','extend_mobile_debuffs','transfer_debuff_shared','reduce_caster_cooldown',

        'status_immunity','reset_cooldown_roll','allied_attack_aura','allied_resistance_aura','trigger_if_selected_status','apply_status_team_roll','inherit_skill_ranks','transfer_debuff_after_attack')

    $newPhase=$phase -cin @('other_ally_turn_end','enemy_turn_end','after_received_aoe','after_enemy_non_attack_ready')

    $special=$op -cin $newOps -or $newPhase -or $to -ceq 'highest_readiness_enemy' -or

        $condition -cin @('recipient_started_unbuffed','caster_debuffed','caster_resistance_at_least_one_hundred_percent','attacker_not_elite_or_boss','own_skill_ready') -or

        ($id -ceq 'c1094.s1' -and $op -ceq 'damage_bonus') -or

        ($id -ceq 'c2015.s3' -and $op -ceq 'damage_bonus') -or
        ($id -ceq 'c2015.s1' -and $op -ceq 'readiness_if_selected_status') -or

        ($id -ceq 'c4042.s2' -and $op -ceq 'heal_target_health_fixed') -or

        ($id -cin @('c4034.s1','c4034.s3') -and $op -ceq 'skill_damage_enhancement_bp' -and $condition -ceq 'none') -or

        ($id -ceq 'c2015.s3' -and $op -ceq 'extend_debuffs') -or

        ($id -ceq 'c1093.s3' -and $op -ceq 'readiness' -and $condition -ceq 'attack_critical') -or

        ($id -ceq 'c2002.s2' -and $op -ceq 'apply_status' -and $phase -cin @('battle_start','turn_end')) -or

        ($id -eq 'c4034.s1' -and $phase -ceq 'turn_start')

    if(-not $special){return $false}

    $valid=$chance -ge 1 -and $chance -le 10000 -and $turns -ge 0 -and $turns -le 60 -and

        $Effect.chanceBonusBp -eq 0 -and $Effect.chanceBonusStatus -ceq 'none'

    $shape=switch($op){

        'forced_miss' {$id -ceq 'c1094.s3' -and $phase -ceq 'impact' -and $to -ceq 'self' -and $n -eq 1}

        'suppress_dual' {$id -ceq 'c2015.s1' -and $phase -ceq 'impact' -and $to -ceq 'self' -and $n -eq 1}

        'romantic_cancel' {$id -ceq 'c1092.s1' -and $phase -ceq 'after_attack' -and $to -ceq 'self' -and $n -eq 0}

        'inherit_skill_ranks' {$id -ceq 'c1092.s4' -and $Skill.hidden -and $phase -ceq 'impact' -and $to -ceq 'self' -and $n -eq 2}

        'opening_attack_from_effectiveness' {$id -ceq 'c2048.s2' -and $phase -ceq 'battle_start' -and $to -ceq 'self' -and $n -eq 900}

        'steal_buff_team' {$id -ceq 'c2054.s2' -and $phase -ceq 'after_hit' -and $to -ceq 'targets' -and $n -eq 2}

        'apply_status_on_miss' {$id -ceq 'c1094.s3' -and $phase -ceq 'after_hit' -and $to -ceq 'targets' -and $turns -eq 2 -and

            (($status -ceq 'AttackDown' -and $n -eq 5000) -or ($status -ceq 'SpeedDown' -and $n -eq 3000) -or ($status -ceq 'HitChanceDown' -and $n -eq 5000))}

        'apply_status_unresistable' {$id -ceq 'c1093.s2' -and $phase -ceq 'after_hit' -and $to -ceq 'targets' -and $status -ceq 'Bleed' -and $turns -eq 2 -and $n -eq 3000}

        'extend_mobile_debuffs' {$id -ceq 'c1094.s2' -and $phase -ceq 'after_hit' -and $to -ceq 'targets' -and $n -eq 1}

        'transfer_debuff_shared' {$id -ceq 'c2010.s1' -and $phase -cin @('after_hit','after_attack') -and $to -ceq 'targets' -and $n -eq 2}

        'reduce_caster_cooldown' {$id -ceq 'c2054.s2' -and $phase -ceq 'after_hit' -and $to -ceq 'targets' -and $n -eq 1 -and $condition -ceq 'recipient_started_unbuffed'}

        'status_immunity' {$id -ceq 'c2010.s2' -and $phase -ceq 'passive' -and $to -ceq 'self' -and $status -cin @('Stun','Sleep','HitChanceDown') -and $n -eq 0 -and $turns -eq 0}

        'reset_cooldown_roll' {$id -ceq 'c4042.s2' -and $phase -ceq 'turn_start' -and $to -ceq 'self' -and $n -eq 2 -and $chance -eq 5000 -and $condition -ceq 'caster_debuff_free'}

        'allied_attack_aura' {$Skill.heroId -ceq 'c4034' -and $phase -ceq 'passive' -and $to -ceq 'allies' -and $n -eq 500}

        'allied_resistance_aura' {$Skill.heroId -ceq 'c4042' -and $phase -ceq 'passive' -and $to -ceq 'allies' -and $n -eq 500}

        'trigger_if_selected_status' {$id -ceq 'c2048.s1' -and $phase -ceq 'after_attack' -and $to -ceq 'self' -and $status -ceq 'Burn' -and $n -eq 4}

        'apply_status_team_roll' {$id -ceq 'c4042.s2' -and $phase -ceq 'after_attack' -and $to -ceq 'allies' -and $status -ceq 'ContinuousHealing' -and $turns -eq 1 -and $n -eq 1500 -and $chance -eq 1000}

        'trigger_skill' {$id -ceq 'c1092.s5' -and $phase -ceq 'after_received_aoe' -and $to -ceq 'attacker' -and $n -eq 4}

        'resource_gain' {$id -ceq 'c1092.s6' -and $phase -ceq 'after_enemy_non_attack_ready' -and $to -ceq 'self' -and $n -eq 20}

        'readiness' {($id -ceq 'c2048.s2' -and $phase -ceq 'other_ally_turn_end' -and $n -eq 1000 -and $condition -ceq 'none') -or

            ($id -ceq 'c2015.s2' -and $phase -ceq 'enemy_turn_end' -and $n -eq 1000 -and $condition -ceq 'own_skill_ready') -or

            ($id -ceq 'c1092.s6' -and $phase -ceq 'after_enemy_non_attack_ready' -and $n -eq 2000 -and $condition -ceq 'none') -or

            ($id -ceq 'c4042.s2' -and $phase -ceq 'after_attack' -and $n -eq 1000 -and $condition -ceq 'caster_resistance_at_least_one_hundred_percent') -or

            ($id -ceq 'c1093.s3' -and $phase -ceq 'after_attack' -and $to -ceq 'allies' -and $n -eq 1500 -and $condition -ceq 'attack_critical')}

        'readiness_if_selected_status' {$id -ceq 'c2015.s1' -and $Skill.target -ceq 'one_enemy' -and $phase -ceq 'after_attack' -and $to -ceq 'self' -and $status -ceq 'Sleep' -and $turns -eq 0 -and $n -eq 2000 -and $condition -ceq 'none'}
        'reduce_readiness' {$id -ceq 'c2048.s3' -and $phase -ceq 'after_hit' -and $to -ceq 'highest_readiness_enemy' -and $n -eq 3000}

        'counterattack' {$id -ceq 'c2010.s2' -and $phase -ceq 'on_attacked' -and $to -ceq 'self' -and $n -eq 0 -and $condition -ceq 'caster_debuffed'}

        'damage_reduction' {$Skill.heroId -ceq 'c4042' -and $phase -ceq 'damage_guard' -and $to -ceq 'self' -and $n -eq 2500 -and $condition -ceq 'attacker_not_elite_or_boss'}

        'damage_bonus' {$phase -ceq 'impact' -and $to -ceq 'self' -and

            (($id -ceq 'c1092.s1' -and $n -eq 2000 -and $condition -ceq 'recipient_started_unbuffed') -or

             ($id -ceq 'c1094.s1' -and $n -eq 3000 -and $condition -ceq 'recipient_started_debuffed') -or

             ($id -ceq 'c2015.s3' -and $n -eq 5000 -and $condition -ceq 'recipient_started_asleep_awakened'))}

        'skill_damage_enhancement_bp' {$id -cin @('c4034.s1','c4034.s3') -and $phase -ceq 'impact' -and $to -ceq 'self' -and $n -eq 1000 -and $condition -ceq 'none'}

        'extend_debuffs' {$id -ceq 'c2015.s3' -and $phase -ceq 'after_attack' -and $to -ceq 'enemies' -and $n -eq 1 -and $condition -ceq 'defeated_target'}

        'transfer_debuff_after_attack' {$id -ceq 'c2002.s3' -and $phase -ceq 'after_attack' -and $to -ceq 'targets' -and $n -eq 0}

        'heal_target_health_fixed' {$id -ceq 'c4042.s2' -and $phase -ceq 'after_attack' -and $to -ceq 'allies' -and $n -eq 2000}

        'apply_status' {($id -ceq 'c2002.s2' -and $status -ceq 'Barrier' -and $turns -eq 2 -and $n -eq 0 -and

            (($phase -ceq 'battle_start' -and $to -ceq 'allies') -or ($phase -ceq 'turn_end' -and $to -ceq 'lowest_health_ally'))) -or

            ($id -ceq 'c4034.s1' -and $phase -ceq 'turn_start' -and $to -ceq 'self' -and $status -ceq 'AttackUp' -and $n -eq 5000 -and $turns -eq 1 -and $condition -ceq 'caster_debuff_free')}

        default {$false}

    }

    $statusOp=$op -cin @('apply_status','apply_status_on_miss','apply_status_unresistable','apply_status_team_roll','status_immunity','trigger_if_selected_status','readiness_if_selected_status')

    if($op -cnotin @('readiness','counterattack','reset_cooldown_roll','reduce_caster_cooldown','damage_bonus','damage_reduction','extend_debuffs','apply_status') -and $condition -cne 'none'){$valid=$false}

    if($op -ceq 'readiness' -and $to -cne $(if($id -ceq 'c1093.s3'){'allies'}else{'self'})){$valid=$false}

    if($op -cnotin @('counterattack','apply_status_on_miss','apply_status_unresistable','apply_status_team_roll','reset_cooldown_roll') -and $chance -ne 10000){$valid=$false}

    if(-not $valid -or -not $shape -or (-not $statusOp -and ($status -cne 'none' -or $turns -ne 0))){throw "Invalid B08 source effect: $($Effect.id)."}

    return $true

}



function Confirm-BattleSolCarrier {
    param($Skill, [object[]]$Program, [object[]]$Skills, [object[]]$Effects)
    if ($Skill.id -cnotin @('c1092.s2','c1092.s5','c1092.s6')) { return $false }
    $members=@{}
    foreach($slot in @(2,4,5,6)) {
        $rows=@($Skills | Where-Object id -CEQ "c1092.s$slot")
        if($rows.Count -ne 1) { throw 'Sol carrier requires unique hidden attack and two passive gates.' }
        $member=$rows[0];$members[$slot]=$member
        if($member.heroId -cne 'c1092' -or $member.slot -ne $slot -or
            $member.hidden -ne ($slot -ne 2) -or $member.soulBurnCost -ne 0 -or
            ($slot -eq 4 -and ($member.target -cne 'one_enemy' -or $member.cooldownTurns -ne 0 -or -not $member.presentationId)) -or
            ($slot -ne 4 -and ($member.target -cne 'passive' -or $member.soulGain -ne 0 -or
                $member.cooldownTurns -ne $(if($slot -eq 2){0}else{2})))) {
            throw 'Invalid Sol carrier or independent passive cooldown shape.'
        }
    }
    if(@($Effects | Where-Object skillId -CEQ 'c1092.s2').Count -ne 0) { throw 'Sol public S2 is an empty enhancement carrier.' }
    $attack=@($Effects | Where-Object skillId -CEQ 'c1092.s4')
    $inherit=@($attack | Where-Object operation -CEQ 'inherit_skill_ranks')
    if(@($attack | Where-Object operation -CEQ 'damage').Count -ne 1 -or $inherit.Count -ne 1 -or
        -not (Confirm-BattleBatch08Effect -Skill $members[4] -Effect $inherit[0])) {
        throw 'Sol hidden attack must inherit the S2 damage ranks.'
    }
    $aoe=@($Effects | Where-Object skillId -CEQ 'c1092.s5')
    $nonAttack=@($Effects | Where-Object skillId -CEQ 'c1092.s6')
    if($aoe.Count -ne 1 -or $aoe[0].operation -cne 'trigger_skill' -or
        -not (Confirm-BattleBatch08Effect -Skill $members[5] -Effect $aoe[0]) -or
        $nonAttack.Count -ne 2 -or @($nonAttack | Where-Object operation -CEQ 'readiness').Count -ne 1 -or
        @($nonAttack | Where-Object operation -CEQ 'resource_gain').Count -ne 1) {
        throw 'Sol requires exactly one AoE counter and the readiness/resource non-attack gate.'
    }
    foreach($row in $nonAttack) {
        if(-not (Confirm-BattleBatch08Effect -Skill $members[6] -Effect $row)) { throw 'Invalid Sol non-attack gate.' }
    }
    return $true
}

function Confirm-BattleReactiveEffect {

    param($Effect)

    $activeCooldown = $Effect.operation -ceq 'awakened_cooldown_reduction' -and $Effect.phase -cne 'after_ally_damaged'

    $special = $activeCooldown -or $Effect.operation -cin @('healing_received_reduction','readiness_other_ally_attacked','reduce_cooldown_ally_death','cleanse_debuffed_ally_group') -or

        $Effect.phase -cin @('after_enemy_non_attack','on_attacked_ready') -or $Effect.recipient -ceq 'attacker' -or

        $Effect.condition -cin @('all_target_attack','other_ally_defeated','recipient_started_below_half','recipient_started_debuffed')

    if (-not $special) { return $false }

    $valid = $Effect.chanceBonusBp -eq 0

    if ($activeCooldown) {

        $valid = $valid -and $Effect.phase -ceq 'impact' -and $Effect.recipient -ceq 'self' -and

            $Effect.status -ceq 'none' -and $Effect.turns -eq 0 -and $Effect.value -eq 1 -and

            $Effect.condition -ceq 'none' -and $Effect.chanceBp -eq 10000

    } elseif ($Effect.operation -ceq 'damage_reduction') {

        $valid = $valid -and $Effect.phase -ceq 'damage_guard' -and $Effect.recipient -ceq 'allies' -and

            $Effect.status -ceq 'none' -and $Effect.turns -eq 0 -and $Effect.value -ge 2500 -and $Effect.value -le 3000 -and

            $Effect.condition -ceq 'all_target_attack' -and $Effect.chanceBp -eq 10000

    } elseif ($Effect.operation -ceq 'healing_received_reduction') {

        $valid = $valid -and $Effect.phase -ceq 'passive' -and $Effect.recipient -ceq 'enemies' -and

            $Effect.status -ceq 'none' -and $Effect.turns -eq 0 -and $Effect.value -ge 3500 -and $Effect.value -le 5000 -and

            $Effect.condition -ceq 'none' -and $Effect.chanceBp -eq 10000

    } elseif ($Effect.phase -ceq 'after_enemy_non_attack') {

        $valid = $valid -and $Effect.operation -ceq 'readiness' -and $Effect.recipient -ceq 'self' -and

            $Effect.status -ceq 'none' -and $Effect.turns -eq 0 -and $Effect.value -eq 2000 -and

            $Effect.condition -ceq 'none' -and $Effect.chanceBp -eq 10000

    } elseif ($Effect.phase -ceq 'on_attacked_ready') {

        $valid = $valid -and $Effect.operation -ceq 'apply_status' -and $Effect.recipient -ceq 'self' -and

            $Effect.turns -eq 1 -and $Effect.condition -ceq 'none' -and $Effect.chanceBp -eq 10000 -and

            (($Effect.status -ceq 'AttackUp' -and $Effect.value -eq 5000) -or ($Effect.status -ceq 'Barrier' -and $Effect.value -eq 0))

    } elseif ($Effect.recipient -ceq 'attacker') {

        $valid = $valid -and $Effect.operation -ceq 'apply_status' -and $Effect.phase -ceq 'on_attacked' -and

            $Effect.status -ceq 'Burn' -and $Effect.turns -eq 1 -and $Effect.value -eq 7000 -and

            $Effect.condition -ceq 'none' -and $Effect.chanceBp -eq 10000

    } elseif ($Effect.operation -ceq 'readiness_other_ally_attacked') {

        $valid = $valid -and $Effect.phase -ceq 'after_ally_damaged' -and $Effect.recipient -ceq 'self' -and

            $Effect.status -ceq 'none' -and $Effect.turns -eq 0 -and $Effect.value -eq 900 -and

            $Effect.condition -ceq 'other_ally_attacked' -and $Effect.chanceBp -eq 10000

    } elseif ($Effect.operation -ceq 'reduce_cooldown_ally_death') {

        $valid = $valid -and $Effect.phase -ceq 'after_unit_defeated' -and $Effect.recipient -ceq 'self' -and

            $Effect.status -ceq 'none' -and $Effect.turns -eq 0 -and $Effect.value -eq 5 -and

            $Effect.condition -ceq 'other_ally_defeated' -and $Effect.chanceBp -eq 10000

    } elseif ($Effect.operation -ceq 'cleanse_debuffed_ally_group') {

        $valid = $valid -and $Effect.phase -ceq 'turn_start' -and $Effect.recipient -ceq 'allies' -and

            $Effect.status -ceq 'none' -and $Effect.turns -eq 0 -and $Effect.value -eq 1 -and

            $Effect.condition -ceq 'none' -and $Effect.chanceBp -ge 8000 -and $Effect.chanceBp -le 10000

    } else {

        $valid = $valid -and $Effect.operation -cin @('heal_target_health','heal_caster_attack') -and

            $Effect.phase -ceq 'impact' -and ($Effect.recipient -ceq 'targets' -or ($Effect.recipient -ceq 'allies' -and $Effect.operation -ceq 'heal_target_health' -and $Effect.condition -ceq 'recipient_started_debuffed')) -and $Effect.status -ceq 'none' -and

            $Effect.turns -eq 0 -and $Effect.value -gt 0 -and $Effect.value -le 10000 -and $Effect.chanceBp -eq 10000 -and

            $Effect.condition -cin @('recipient_started_below_half','recipient_started_debuffed')

    }

    if (-not $valid) { throw "Invalid reactive aura, grouped proc or cast-start fact effect: $($Effect.id)." }

    return $true

}



function Confirm-BattleBatch06Effect {

    param($Effect)

    # Finite typed row forms from the pinned B06 source, not a generic operation allowlist.

    $forms = @{

        power_override = @('impact|self|none|0|10000|10000|caster_started_kiris_focus')

        consume_cast_status = @('after_attack|self|KirisFocus|0|0|10000|caster_started_kiris_focus')

        target_max_health_damage = @('after_attack|targets|none|0|1000|10000|recipient_started_asleep',

            'after_attack|targets|none|0|2000|10000|recipient_started_asleep',

            'after_attack|targets|none|0|1000|10000|recipient_started_asleep_unawakened',

            'after_attack|targets|none|0|2000|10000|recipient_started_asleep_awakened')

        targeted_damage_multiplier = @('impact|self|none|0|3500|10000|none')

        transfer_debuff_all = @('after_attack|targets|none|0|10|7500|none')

        debuff_attack = @('passive|self|none|0|2000|10000|none')

        debuff_speed = @('passive|self|none|0|1000|10000|none')

        debuff_extra_turn = @('after_attack|self|none|0|0|1000|none')

        control_immunity = @('passive|self|none|0|0|10000|none')

        random_enemy_status = @('turn_start|self|Targeted|2|1500|8000|none')

        outgoing_lifesteal = @('passive|allies|none|0|500|10000|none')

        death_team_heal = @('after_unit_defeated|allies|none|0|2000|10000|none')

        death_readiness = @('after_unit_defeated|self|none|0|1000|10000|none')

        apply_status = @('impact|self|KirisFocus|1|0|10000|none',

            'after_attack|lowest_health_ally|ReviveBuff|2|3000|10000|awakened_kill',

            'after_hit|targets|Poison|2|500|3500|caster_not_started_kiris_focus',

            'after_hit|targets|Poison|2|500|10000|caster_started_kiris_focus')

        extend_debuffs = @('after_hit|targets|none|0|1|10000|caster_not_started_kiris_focus',

            'after_hit|targets|none|0|2|10000|caster_started_kiris_focus')

        reduce_own_cooldown = @('after_attack|self|none|0|4|10000|caster_health_at_least_eighty_percent')

    }

    $operations = @('power_override','consume_cast_status','target_max_health_damage','targeted_damage_multiplier','transfer_debuff_all',

        'debuff_attack','debuff_speed','debuff_extra_turn','control_immunity','random_enemy_status','outgoing_lifesteal','death_team_heal','death_readiness')

    $conditions = @('caster_started_kiris_focus','caster_not_started_kiris_focus','recipient_started_asleep',

        'recipient_started_asleep_unawakened','recipient_started_asleep_awakened','caster_health_at_least_eighty_percent')

    if ($Effect.operation -cnotin $operations -and $Effect.condition -cnotin $conditions -and $Effect.status -cnotin @('KirisFocus','ReviveBuff')) { return $false }

    $valid = $Effect.chanceBonusStatus -ceq 'none' -and $Effect.chanceBonusBp -eq 0

    foreach ($field in @('value','turns','chanceBp','chanceBonusBp')) {

        $valid = $valid -and ($Effect.$field -is [int] -or $Effect.$field -is [long])

    }

    $signature = @($Effect.phase,$Effect.recipient,$Effect.status,$Effect.turns,$Effect.value,$Effect.chanceBp,$Effect.condition) -join '|'

    $maidReviveBuff = $Effect.skillId -ceq 'c2049.s3' -and $Effect.operation -ceq 'apply_status' -and

        $signature -ceq 'impact|allies|ReviveBuff|3|3000|10000|none'

    if (-not $valid -or (-not $maidReviveBuff -and ($Effect.operation -cnotin $forms.Keys -or $signature -cnotin $forms[$Effect.operation]))) {

        throw "Invalid B06 typed effect arguments: $($Effect.id)."

    }

    return $true

}



function Confirm-BattleExtendedEffect {

    param($Effect)

    if (Confirm-BattleBatch06Effect -Effect $Effect) { return }

    if (Confirm-BattleReactiveEffect -Effect $Effect) { return }

    $fixedPassive = $Effect.operation -cin @('passive_attack_fixed','passive_critical_resistance_fixed','passive_effect_resistance_fixed','passive_dual_chance')

    $momentum = $Effect.operation -cin @('stack_attack_momentum','stack_speed_momentum')

    $afterCasterReadiness = $Effect.operation -ceq 'readiness' -and $Effect.phase -ceq 'after_caster_attack'

    if ($fixedPassive -or $momentum -or $afterCasterReadiness -or $Effect.operation -ceq 'reduce_debuff_durations') {

        $valid = $Effect.chanceBp -eq 10000

        if ($fixedPassive) {

            $valid = $valid -and $Effect.phase -ceq 'passive' -and $Effect.recipient -ceq 'self' -and

                $Effect.status -ceq 'none' -and $Effect.turns -eq 0 -and $Effect.condition -ceq 'none' -and

                $Effect.value -gt 0 -and $Effect.value -le 10000

        } elseif ($momentum) {

            $expectedStatus = if ($Effect.operation -ceq 'stack_attack_momentum') { 'AttackMomentum' } else { 'SpeedMomentum' }

            $valid = $valid -and $Effect.phase -ceq 'after_caster_attack' -and $Effect.recipient -ceq 'self' -and

                $Effect.status -ceq $expectedStatus -and $Effect.turns -eq 5 -and $Effect.condition -ceq 'none' -and

                $Effect.value -gt 0 -and $Effect.value -le 10000

        } elseif ($afterCasterReadiness) {

            $valid = $valid -and $Effect.status -ceq 'none' -and $Effect.turns -eq 0 -and $Effect.value -gt 0 -and $Effect.value -le 10000 -and

                (($Effect.recipient -ceq 'other_allies' -and $Effect.condition -ceq 'attack_hit') -or

                 ($Effect.recipient -ceq 'allies' -and $Effect.condition -ceq 'dual_attack'))

        } else {

            $valid = $valid -and $Effect.phase -ceq 'before_attack' -and $Effect.recipient -ceq 'allies' -and

                $Effect.status -ceq 'none' -and $Effect.turns -eq 0 -and ($Effect.value -eq 1 -or

                    ($Effect.value -eq 2 -and $Effect.skillId -cin @('c2028.s3','c4034.s3'))) -and $Effect.condition -ceq 'none'

        }

        if (-not $valid) { throw "Invalid fixed passive, attack completion or debuff duration effect: $($Effect.id)." }

        return

    }

    $valid = $true

    switch -CaseSensitive ($Effect.operation) {

        'attacked_status_proc' { $valid = $Effect.phase -ceq 'on_attacked' -and $Effect.status -ceq 'Stealth' -and $Effect.turns -eq 1 -and $Effect.value -eq 0 }

        'heal_target_health' {

            if ($Effect.phase -cne 'turn_start') { return }

            $valid = $Effect.status -ceq 'none' -and $Effect.turns -eq 0 -and $Effect.value -gt 0 -and $Effect.value -le 10000

        }

        'reflect_on_critical' { $valid = $Effect.phase -ceq 'passive' -and $Effect.status -ceq 'none' -and $Effect.turns -eq 0 -and $Effect.value -gt 0 -and $Effect.value -le 10000 }

        'readiness_single_ally' { $valid = $Effect.phase -ceq 'after_ally_damaged' -and $Effect.status -ceq 'none' -and $Effect.turns -eq 0 -and $Effect.value -gt 0 -and $Effect.value -le 10000 }

        'defense_on_attacked' { $valid = $Effect.phase -ceq 'on_attacked' -and $Effect.status -ceq 'none' -and $Effect.turns -eq 3 -and $Effect.value -gt 0 -and $Effect.value -le 10000 }

        'defense_every_hits' { $valid = $Effect.phase -ceq 'on_attacked' -and $Effect.status -ceq 'DefenseUp' -and $Effect.turns -eq 2 -and $Effect.value -eq 4 }

        default {

            if ($Effect.phase -cne 'on_evasion') { return }

            $valid = ($Effect.operation -ceq 'reduce_third_cooldown' -and $Effect.status -ceq 'none' -and $Effect.value -eq 1 -and $Effect.turns -eq 0) -or

                ($Effect.operation -ceq 'apply_status' -and $Effect.status -ceq 'SpeedUp' -and $Effect.value -eq 3000 -and $Effect.turns -eq 2)

        }

    }

    $validChance = if ($Effect.operation -ceq 'attacked_status_proc') { $Effect.chanceBp -gt 0 -and $Effect.chanceBp -le 10000 } else { $Effect.chanceBp -eq 10000 }

    $allowedCondition = $Effect.condition -ceq 'none' -or ($Effect.skillId -ceq 'c4003.s2' -and

        $Effect.operation -ceq 'heal_target_health' -and $Effect.phase -ceq 'turn_start' -and

        $Effect.condition -ceq 'caster_health_below_9999_bp')

    if (-not $valid -or $Effect.recipient -cne 'self' -or -not $validChance -or -not $allowedCondition) {

        throw "Invalid critical reflection, guard growth or evasion effect: $($Effect.id)."

    }

}



function Confirm-BattleBatch06Program {

    param($Skill, [object[]]$Program)

    if ($Skill.id -cnotmatch '\Ac30[67][1-5]\.s[123]\z') { return }

    $bindings = @{

        power_override=@('c3063.s1'); consume_cast_status=@('c3063.s1','c3063.s2')

        target_max_health_damage=@('c3073.s3'); targeted_damage_multiplier=@('c3065.s1')

        transfer_debuff_all=@('c3074.s3'); debuff_attack=@('c3074.s2'); debuff_speed=@('c3074.s2')

        debuff_extra_turn=@('c3074.s1'); control_immunity=@('c3074.s2'); random_enemy_status=@('c3065.s2')

        outgoing_lifesteal=@('c3075.s2'); death_team_heal=@('c3075.s2'); death_readiness=@('c3075.s2')

    }

    $valid = $true

    foreach ($effect in $Program) {

        Confirm-BattleExtendedEffect -Effect $effect

        if (($effect.operation -cin $bindings.Keys -and $Skill.id -cnotin $bindings[$effect.operation]) -or

            ($effect.status -ceq 'KirisFocus' -and $effect.operation -ceq 'apply_status' -and $Skill.id -cne 'c3063.s3') -or

            ($effect.status -ceq 'ReviveBuff' -and $Skill.id -cne 'c3072.s3') -or

            ($effect.condition -cin @('caster_started_kiris_focus','caster_not_started_kiris_focus') -and $Skill.id -cnotin @('c3063.s1','c3063.s2')) -or

            ($effect.condition -ceq 'caster_health_at_least_eighty_percent' -and $Skill.id -cne 'c3064.s2')) { $valid = $false }

    }

    switch -CaseSensitive ($Skill.id) {

        'c3061.s2' {

            $rows=@($Program|Where-Object operation -CEQ 'target_health_rate_bonus')

            $valid=$valid -and $rows.Count -eq 2 -and @($rows|Where-Object {$_.phase -ceq 'impact' -and $_.recipient -ceq 'self' -and $_.status -ceq 'none' -and $_.turns -eq 0 -and $_.chanceBp -eq 10000 -and $_.chanceBonusBp -eq 0 -and (($_.value -eq 500 -and $_.condition -ceq 'none') -or ($_.value -eq 350 -and $_.condition -ceq 'soul_burn'))}).Count -eq 2 -and @($rows|Where-Object condition -CEQ 'none').Count -eq 1

        }

        'c3062.s1' { $valid=$valid -and @($Program|Where-Object {$_.operation -ceq 'reduce_cooldown' -and $_.phase -ceq 'after_attack' -and $_.recipient -ceq 'self' -and $_.status -ceq 'none' -and $_.turns -eq 0 -and $_.value -eq 1 -and $_.condition -ceq 'attack_critical' -and $_.chanceBp -eq 10000}).Count -eq 1 }

        'c3063.s1' {

            $poison=@($Program|Where-Object {$_.operation -ceq 'apply_status' -and $_.status -ceq 'Poison'})

            $valid=$valid -and $poison.Count -eq 4 -and @($poison|Where-Object condition -CEQ 'caster_not_started_kiris_focus').Count -eq 1 -and @($poison|Where-Object condition -CEQ 'caster_started_kiris_focus').Count -eq 3 -and @($Program|Where-Object operation -CEQ 'power_override').Count -eq 1 -and @($Program|Where-Object operation -CEQ 'consume_cast_status').Count -eq 1

        }

        'c3063.s2' { $valid=$valid -and @($Program|Where-Object operation -CEQ 'extend_debuffs').Count -eq 2 -and @($Program|Where-Object {$_.operation -ceq 'extend_debuffs' -and $_.condition -ceq 'caster_not_started_kiris_focus'}).Count -eq 1 -and @($Program|Where-Object {$_.operation -ceq 'extend_debuffs' -and $_.condition -ceq 'caster_started_kiris_focus'}).Count -eq 1 -and @($Program|Where-Object operation -CEQ 'consume_cast_status').Count -eq 1 }

        'c3063.s3' { $valid=$valid -and @($Program|Where-Object {$_.operation -ceq 'apply_status' -and $_.status -ceq 'KirisFocus'}).Count -eq 1 }

        'c3064.s2' { $valid=$valid -and @($Program|Where-Object {$_.operation -ceq 'reduce_own_cooldown' -and $_.condition -ceq 'caster_health_at_least_eighty_percent'}).Count -eq 1 }

        'c3065.s1' { $valid=$valid -and @($Program|Where-Object operation -CEQ 'targeted_damage_multiplier').Count -eq 1 }

        'c3065.s2' { $valid=$valid -and $Program.Count -eq 1 -and $Program[0].operation -ceq 'random_enemy_status' }

        'c3065.s3' { $stuns=@($Program|Where-Object {$_.operation -ceq 'apply_status' -and $_.status -ceq 'Stun'});$valid=$valid -and $stuns.Count -eq 2 -and @($stuns|Where-Object {$_.condition -ceq 'caster_skill_not_awakened' -and $_.turns -eq 1}).Count -eq 1 -and @($stuns|Where-Object {$_.condition -ceq 'caster_skill_awakened' -and $_.turns -eq 2}).Count -eq 1 }

        'c3071.s3' { $valid=$valid -and @($Program|Where-Object {$_.operation -ceq 'apply_status' -and $_.phase -ceq 'after_attack' -and $_.recipient -ceq 'self' -and $_.status -ceq 'DefenseUp' -and $_.turns -eq 2 -and $_.value -eq 6000 -and $_.condition -ceq 'none' -and $_.chanceBp -eq 10000}).Count -eq 1 }

        'c3072.s3' { $revive=@($Program|Where-Object status -CEQ 'ReviveBuff');$heal=@($Program|Where-Object operation -CEQ 'team_lifesteal');$valid=$valid -and $revive.Count -eq 1 -and $heal.Count -eq 1 -and $heal[0].order -lt $revive[0].order }

        'c3073.s3' { $rows=@($Program|Where-Object operation -CEQ 'target_max_health_damage');$valid=$valid -and $rows.Count -eq 2 -and @($rows|Where-Object condition -CEQ 'recipient_started_asleep_unawakened').Count -eq 1 -and @($rows|Where-Object condition -CEQ 'recipient_started_asleep_awakened').Count -eq 1 }

        'c3074.s1' { $valid=$valid -and @($Program|Where-Object operation -CEQ 'debuff_extra_turn').Count -eq 1 }

        'c3074.s2' { $valid=$valid -and $Program.Count -eq 3 -and @($Program|Where-Object operation -CEQ 'debuff_attack').Count -eq 1 -and @($Program|Where-Object operation -CEQ 'debuff_speed').Count -eq 1 -and @($Program|Where-Object operation -CEQ 'control_immunity').Count -eq 1 }

        'c3074.s3' { $transfer=@($Program|Where-Object operation -CEQ 'transfer_debuff_all');$cleanse=@($Program|Where-Object {$_.operation -ceq 'cleanse_all' -and $_.phase -ceq 'after_attack' -and $_.recipient -ceq 'self' -and $_.value -eq 0 -and $_.condition -ceq 'none' -and $_.chanceBp -eq 10000});$valid=$valid -and $transfer.Count -eq 1 -and $cleanse.Count -eq 1 -and $transfer[0].order -lt $cleanse[0].order }

        'c3075.s2' { $valid=$valid -and $Program.Count -eq 3 -and @($Program|Where-Object operation -CEQ 'outgoing_lifesteal').Count -eq 1 -and @($Program|Where-Object operation -CEQ 'death_team_heal').Count -eq 1 -and @($Program|Where-Object operation -CEQ 'death_readiness').Count -eq 1 }

    }

    if (-not $valid) { throw "Invalid B06 source effect pairing: $($Skill.id)." }

}



function Confirm-BattleBatch06Enhancement {

    param($Skill, [object[]]$Program, $Enhancement)

    if ($Skill.id -cnotmatch '\Ac30[67][1-5]\.s[123]\z') { return }

    $value=$Enhancement.value

    $valid=($value -is [int] -or $value -is [long]) -and $value -gt 0

    $consumer=switch -CaseSensitive ($Enhancement.kind) {

        'damage_bp' { $value -in @(500,1000,1500) -and @($Program|Where-Object operation -CEQ 'damage').Count -gt 0 }

        'healing_bp' { $value -eq 1500 -and @($Program|Where-Object {$_.operation -cin @('lifesteal','team_lifesteal')}).Count -gt 0 }

        'cooldown_turns' { $value -eq 1 -and $Skill.cooldownTurns -gt 0 }

        'readiness_bp' { $value -in @(200,300,1000) -and @($Program|Where-Object operation -CEQ 'reduce_readiness').Count -gt 0 }

        'soul_gain' { $value -eq 2 -and $Skill.id -cin @('c3061.s3','c3062.s3','c3063.s3','c3064.s3') }

        'effect_chance_bp' {

            ($Skill.id -ceq 'c3074.s1' -and $value -in @(200,300) -and @($Program|Where-Object operation -CEQ 'debuff_extra_turn').Count -eq 1) -or

            ($Skill.id -ceq 'c3065.s2' -and $value -in @(500,1000) -and @($Program|Where-Object operation -CEQ 'random_enemy_status').Count -eq 1) -or

            ($Skill.id -cnotin @('c3074.s1','c3065.s2') -and $value -in @(500,1000,1500) -and @($Program|Where-Object {$_.operation -cin @('apply_status','transfer_debuff_all') -and $_.chanceBp -lt 10000}).Count -gt 0)

        }

        'passive_stat_bp' {

            ($Skill.id -ceq 'c3074.s2' -and $value -in @(500,1000) -and @($Program|Where-Object operation -CEQ 'debuff_attack').Count -eq 1 -and @($Program|Where-Object operation -CEQ 'debuff_speed').Count -eq 1) -or

            ($Skill.id -ceq 'c3075.s2' -and $value -in @(50,100,200) -and @($Program|Where-Object operation -CEQ 'outgoing_lifesteal').Count -eq 1)

        }

        default { $false }

    }

    if (-not $valid -or -not $consumer) { throw "Invalid B06 enhancement value or consumer: $($Enhancement.id)." }

}



function Confirm-BattleBatch07Effect {

    param($Skill, $Effect, [bool]$HasDamage)

    $op = $Effect.operation

    $phase = $Effect.phase

    $recipient = $Effect.recipient

    $status = $Effect.status

    $condition = $Effect.condition

    $value = $Effect.value

    $turns = $Effect.turns

    if ($Effect.chanceBonusStatus -ceq 'Lovely' -or $op -ceq 'shorten_then_apply') {

        $branch = ($op -ceq 'apply_status' -and $condition -ceq 'caster_skill_not_awakened' -and $value -eq 0) -or

            ($op -ceq 'shorten_then_apply' -and $condition -ceq 'caster_skill_awakened' -and $value -eq 2)

        if ($Skill.target -cne 'all_enemies' -or -not $HasDamage -or $Skill.soulBurnKind -cne 'ignore_resistance' -or

            $phase -cne 'after_hit' -or $recipient -cne 'targets' -or $status -cne 'Unhealable' -or $turns -ne 2 -or

            $Effect.chanceBp -ne 6000 -or $Effect.chanceBonusStatus -cne 'Lovely' -or $Effect.chanceBonusBp -ne 2000 -or -not $branch) {

            throw "Invalid Lovely-conditioned resistance group: $($Effect.id)."

        }

        return

    }

    $valid = switch -CaseSensitive ($op) {

        { $_ -cin @('fire_allied_attack_aura','fire_allied_effectiveness_aura') } {

            $phase -ceq 'passive' -and $recipient -ceq 'allies' -and $status -ceq 'none' -and

                $turns -eq 0 -and $value -eq 1000 -and $condition -ceq 'none'

        }

        'lowest_health_ally_lifesteal' { $phase -ceq 'after_attack' -and $HasDamage -and

            $recipient -ceq 'lowest_health_ally' -and $status -ceq 'none' -and $turns -eq 0 -and

            $value -gt 0 -and $value -le 10000 -and $condition -ceq 'none' }

        'trigger_random_for_each_critical' { $phase -ceq 'after_attack' -and $HasDamage -and

            $recipient -ceq 'self' -and $status -ceq 'none' -and $turns -eq 0 -and $value -eq 4 -and

            $condition -ceq 'caster_skill_awakened' -and $Skill.target -ceq 'all_enemies' }

        'inherit_basic_skill_ranks' { $Skill.hidden -and $Skill.slot -eq 4 -and $phase -ceq 'impact' -and

            $recipient -ceq 'self' -and $status -ceq 'none' -and $turns -eq 0 -and $value -eq 1 -and

            $condition -ceq 'none' -and $HasDamage }

        'passive_dual_chance_fixed' { $phase -ceq 'passive' -and $recipient -ceq 'self' -and

            $status -ceq 'none' -and $turns -eq 0 -and $value -gt 0 -and $value -le 10000 -and $condition -ceq 'none' }

        { $_ -cin @('skill_damage_enhancement_bp','injury_base_damage_bp') } {

            $phase -ceq 'impact' -and $recipient -ceq 'self' -and $status -ceq 'none' -and $turns -eq 0 -and

                $value -gt 0 -and $value -le 10000 -and $condition -ceq 'none'

        }

        'extend_cooldown_once' { $phase -ceq 'after_hit' -and $HasDamage -and $recipient -ceq 'targets' -and

            $status -ceq 'none' -and $turns -eq 0 -and $value -in (1..4) -and

            $condition -cin @('none','caster_own_turn_recipient_light','caster_own_turn_recipient_not_light') }

        'heal_target_health_fixed' { $recipient -ceq 'allies' -and $status -ceq 'none' -and

            $turns -eq 0 -and $value -gt 0 -and $value -le 10000 -and

            (($phase -ceq 'turn_start' -and $condition -ceq 'none') -or

             ($phase -ceq 'after_attack' -and $condition -ceq 'team_all_fire')) }

        'readiness_roll' { $phase -ceq 'turn_end' -and $recipient -ceq 'self' -and

            $status -ceq 'none' -and $turns -eq 0 -and $value -gt 0 -and $value -le 10000 -and

            $condition -ceq 'none' -and $Effect.chanceBp -gt 0 -and $Effect.chanceBp -lt 10000 }

        'counter_with_skill' { $phase -ceq 'on_light_ally_attacked' -and $recipient -ceq 'self' -and

            $status -ceq 'none' -and $turns -eq 0 -and $value -eq $Skill.slot -and $Skill.target -ceq 'all_enemies' -and

            $HasDamage -and $condition -ceq 'none' -and $Effect.chanceBp -gt 0 -and $Effect.chanceBp -le 10000 }

        'force_dual_exclusive' { $phase -ceq 'after_attack' -and $Skill.slot -eq 1 -and $Skill.target -ceq 'one_enemy' -and

            $HasDamage -and $recipient -ceq 'self' -and $status -ceq 'none' -and $turns -eq 0 -and

            $value -eq 0 -and $condition -ceq 'caster_lovely' }

        'target_speed_damage_ppm' { $phase -ceq 'impact' -and $recipient -ceq 'self' -and $status -ceq 'none' -and

            $turns -eq 0 -and $value -gt 0 -and $value -le 10000 -and $condition -ceq 'caster_skill_awakened' }

        'reduce_enemy_soul' { $phase -ceq 'after_attack' -and $recipient -ceq 'targets' -and $status -ceq 'none' -and

            $turns -eq 0 -and $value -gt 0 -and $value -le 80 -and $condition -ceq 'none' -and $HasDamage }

        'ready_evasion' { $phase -ceq 'impact' -and $recipient -ceq 'self' -and $status -ceq 'none' -and

            $turns -eq 0 -and $value -gt 0 -and $value -le 10000 -and $Skill.cooldownTurns -gt 0 -and $condition -ceq 'none' }

        'effectiveness_bonus' { $phase -ceq 'impact' -and $recipient -ceq 'self' -and $status -ceq 'none' -and

            $turns -eq 0 -and $value -gt 0 -and $value -le 10000 -and $condition -ceq 'none' }

        'additional_damage_reduction' { $phase -ceq 'damage_guard' -and $recipient -ceq 'allies' -and $status -ceq 'none' -and

            $turns -eq 0 -and $value -gt 0 -and $value -le 10000 -and $condition -ceq 'battle_pvp' }

        'readiness_if_selected_status' { $phase -ceq 'after_attack' -and $recipient -cin @('self','other_allies') -and

            $status -ceq 'Stun' -and $turns -eq 0 -and $value -gt 0 -and $value -le 10000 -and

            $Skill.target -ceq 'one_enemy' -and $HasDamage -and $condition -ceq 'none' }

        default {

            if ($phase -cin @('on_light_attacked','after_light_enemy_turn') -or $recipient -ceq 'random_ally') {

                $op -ceq 'readiness_fixed' -and $status -ceq 'none' -and $turns -eq 0 -and $value -gt 0 -and

                    $value -le 10000 -and $condition -ceq 'none' -and

                    (($phase -ceq 'on_light_attacked' -and $recipient -ceq 'other_allies') -or

                     ($phase -ceq 'after_light_enemy_turn' -and $recipient -ceq 'self') -or

                     ($phase -ceq 'after_attack' -and $recipient -ceq 'random_ally' -and $HasDamage))

            } elseif ($condition -cin @('caster_health_at_least_9999_bp','caster_health_below_9999_bp')) {

                $phase -ceq 'turn_start' -and $recipient -ceq 'self' -and $status -ceq 'none' -and

                    $value -gt 0 -and $value -le 10000 -and

                    (($condition -ceq 'caster_health_at_least_9999_bp' -and $op -ceq 'caster_health_barrier' -and $turns -eq 2) -or

                     ($condition -ceq 'caster_health_below_9999_bp' -and $op -ceq 'heal_target_health' -and $turns -eq 0))

            } elseif ($condition -ceq 'caster_resistance_at_least_two_hundred_percent') {

                $recipient -ceq 'self' -and $value -gt 0 -and $value -le 10000 -and $status -ceq 'none' -and $turns -eq 0 -and

                    (($phase -ceq 'impact' -and $op -ceq 'defense_penetration') -or

                     ($phase -ceq 'damage_guard' -and $op -ceq 'attack_damage_limit'))

            } elseif ($status -ceq 'Lovely') {

                $op -ceq 'apply_status' -and $phase -ceq 'impact' -and $recipient -ceq 'self' -and $turns -eq 3 -and

                    $value -eq 0 -and $condition -ceq 'none' -and $Skill.slot -eq 3 -and $Skill.target -ceq 'all_allies'

            } elseif ($phase -ceq 'after_any_unit_defeated') {

                $recipient -ceq 'self' -and $Skill.target -ceq 'passive' -and $Skill.cooldownTurns -eq 1 -and

                    $condition -ceq 'none' -and (($op -ceq 'apply_status' -and $status -ceq 'AttackUp' -and $turns -eq 1 -and

                    $value -eq 5000) -or ($op -ceq 'readiness' -and $status -ceq 'none' -and $turns -eq 0 -and $value -gt 0 -and $value -le 10000))

            } elseif ($recipient -ceq 'lowest_two_health_allies' -or ($Skill.target -ceq 'passive' -and $op -ceq 'heal')) {

                $op -ceq 'heal' -and $phase -ceq 'turn_start' -and $recipient -ceq 'lowest_two_health_allies' -and

                    $Skill.target -ceq 'passive' -and $Skill.casterHealthHealBp -gt 0 -and $Skill.casterHealthHealBp -le 10000 -and

                    $status -ceq 'none' -and $turns -eq 0 -and $value -eq 0 -and $condition -ceq 'none'

            } elseif ($condition -ceq 'recipient_stunned') {

                $op -ceq 'defense_penetration' -and $phase -ceq 'impact' -and $recipient -ceq 'self' -and

                    $status -ceq 'none' -and $turns -eq 0 -and $value -gt 0 -and ($value + [int]$Skill.defensePenetrationBp) -le 10000

            } else {

                return

            }

        }

    }

    if (-not $valid -or ($Effect.chanceBp -ne 10000 -and $op -cnotin @('readiness_roll','counter_with_skill')) -or $Effect.chanceBonusStatus -cne 'none' -or $Effect.chanceBonusBp -ne 0) {

        throw "Invalid B07 typed effect arguments: $($Effect.id)."

    }

}



$script:BattleBeneficialStatuses = @('AttackUp','DefenseUp','Immunity','Barrier','Counter','SpeedUp','EvasionUp','CriticalResistanceUp','Stealth','Indomitable',

        'GreaterSpeedUp','CriticalDamageUp','EffectivenessUp','Invincible','CriticalChanceUp','ContinuousHealing',

        'Immortality','GreaterAttackUp','DamageLimit','SpiritlordProtection','Rage','Reflect','SkillNullifier','Vigor','Perception','MagicBarrier','Idol','PenetrationResistanceUp','SpiritBlessing','WeaknessExploit','Phantom','Escort','ReviveBuff','MindsEye','EffectResistanceUp','Lifesteal','BloodAura')

$script:BattleHarmfulStatuses = @('Stun','SpeedDown','AttackDown','DefenseDown','Unhealable','Silence','Provoke','Poison','Burn','Bleed',

        'HitChanceDown','Unbuffable','Targeted','Bomb','VampiricTouch','MagicNail','Sleep','Restrict','Bind','Venom','Frostbite','Rupture','Curse','Laceration')

function New-BattleRowIndex {
    param([object[]]$Rows, [string]$Field)

    # Preserve source order and duplicates. The validation below must still see ambiguous IDs.
    # Match PowerShell -ceq, including its invariant culture comparison.
    $index = [hashtable]::new([StringComparer]::InvariantCulture)
    foreach ($row in $Rows) {
        $key = [string]$row.$Field
        if (-not $index.ContainsKey($key)) { $index[$key] = [Collections.Generic.List[object]]::new() }
        $index[$key].Add($row)
    }
    foreach ($key in @($index.Keys)) { $index[$key] = $index[$key].ToArray() }
    return $index
}

function New-BattleCatalogData {

    param([string]$Repo, [string]$JsonDir, [object[]]$CharacterMessages)



    $heroes = @(Get-Content -LiteralPath (Resolve-NamePath -Path (Join-Path $JsonDir 'battle_battleheroes.json')) -Raw -Encoding UTF8 | ConvertFrom-Json)

    . (Resolve-NamePath -Path (Join-Path $PSScriptRoot 'SpecialtyCatalog.ps1') -Executable)

    $specialties = @(Read-BattleSpecialties -JsonDir $JsonDir -Heroes $heroes)

    $growthPresets = @(Get-Content -LiteralPath (Resolve-NamePath -Path (Join-Path $JsonDir 'battle_battlegrowthpresets.json')) -Raw -Encoding UTF8 | ConvertFrom-Json)

    $awakeningSteps = @(Get-Content -LiteralPath (Resolve-NamePath -Path (Join-Path $JsonDir 'battle_battleawakeningsteps.json')) -Raw -Encoding UTF8 | ConvertFrom-Json)

    $skills = @(Get-Content -LiteralPath (Resolve-NamePath -Path (Join-Path $JsonDir 'battle_battleskills.json')) -Raw -Encoding UTF8 | ConvertFrom-Json)

    $iconDir = 'Assets/Game/Modules/BattleScene/Res/Textures/Hud/Skills'

    foreach ($skill in $skills) {

        foreach ($field in @('iconAsset', 'speedUpIconAsset', 'alternateIconAsset')) {

            $icon = [string]$skill.($field)

            if ($icon.Length -eq 0) { continue }

            if ($icon -cnotmatch '\A[a-z0-9_]+\.png\z') {

                throw "Battle skill icon must be a file name: $($skill.id).$field."

            }

            $skill.($field) = "$iconDir/$icon"

        }

    }

    $effects = @(Get-Content -LiteralPath (Resolve-NamePath -Path (Join-Path $JsonDir 'battle_battleskilleffects.json')) -Raw -Encoding UTF8 | ConvertFrom-Json)

    $enhancements = @(Get-Content -LiteralPath (Resolve-NamePath -Path (Join-Path $JsonDir 'battle_battleskillenhancements.json')) -Raw -Encoding UTF8 | ConvertFrom-Json)

    $messages = @(Get-Content -LiteralPath (Resolve-NamePath -Path (Join-Path $JsonDir 'battle_battlemessages.json')) -Raw -Encoding UTF8 | ConvertFrom-Json)




    # The pinned Luban turns blank nullable numeric CSV cells into zero. Keep source presence separate from a legitimate explicit zero.

    $sourceSkillRows = @(([IO.File]::ReadAllText((Resolve-NamePath -Path (Join-Path $Repo 'Config/Tables/battle_skills.csv'))) -replace '\A##,', 'note,') | ConvertFrom-Csv)



    if ($heroes.Count -eq 0) { throw 'Battle catalog requires at least one hero.' }

    foreach ($message in $messages) {

        # Quoted CSV fields retain physical newlines; canonicalize before JSON escapes them.
        $message.zhCn = ([string]$message.zhCn).Replace("`r`n", "`n").Replace("`r", "`n")

        if ($message.key -cnotmatch '\Abattle\.[a-z][a-z0-9_]*(?:\.[a-z][a-z0-9_]*)+\z' -or

            [string]::IsNullOrWhiteSpace($message.zhCn)) {

            throw "Battle localization is invalid: $($message.key)."

        }

    }



    $beneficialStatuses = $script:BattleBeneficialStatuses
    $harmfulStatuses = $script:BattleHarmfulStatuses
    $validStatuses = @('none','CriticalCharge','DeathGrowth','DefenseGrowth','GuardHitCount','AttackMomentum','SpeedMomentum','KirisFocus','Lovely') + $beneficialStatuses + $harmfulStatuses



    $heroClasses = @('knight','warrior','thief','ranger','mage','soul_weaver')

    $zodiacs = @('aries','taurus','gemini','cancer','leo','virgo','libra','scorpio','sagittarius','capricorn','aquarius','pisces')

    foreach ($preset in $growthPresets) {

        if ($preset.id -cnotmatch '\A[a-z][a-z0-9_]*\z' -or

            $preset.heroClass -cnotin $heroClasses -or $preset.zodiac -cnotin $zodiacs) {

            throw "Battle growth preset is invalid: $($preset.id)."

        }

    }



    # Each export owns its input snapshot, including the presence of coefficients in the source CSV.
    $effectsBySkill = New-BattleRowIndex -Rows $effects -Field skillId
    $enhancementsBySkill = New-BattleRowIndex -Rows $enhancements -Field skillId
    $sourceById = New-BattleRowIndex -Rows $sourceSkillRows -Field id
    $skillsByHero = New-BattleRowIndex -Rows $skills -Field heroId
    $awakeningByHero = New-BattleRowIndex -Rows $awakeningSteps -Field heroId

    $heroNames = foreach ($hero in $heroes) {

        $id = $hero.id

        if ($id -cnotmatch '\Ac[0-9]{4}\z' -or $hero.element -cnotin @('fire','ice','wind','light','dark') -or

            $hero.heroClass -cnotin $heroClasses -or

            $hero.zodiac -cnotin $zodiacs -or

            $hero.variant -cnotmatch '\A[a-z][a-z0-9_]*\z' -or

            $hero.baseStars -gt $hero.stars -or $hero.awakenings -gt $hero.stars) {

            throw "Battle hero profile is invalid: $id."

        }

        if ($hero.resourceKind -cnotin @('none','focus','fighting_spirit') -or

            (($hero.resourceKind -ceq 'none') -ne ($hero.resourceMaximum -eq 0)) -or

            $hero.resourceTurnGain -gt $hero.resourceMaximum -or $hero.resourceAttackedSpend -gt $hero.resourceMaximum -or

            $hero.resourceOpeningGain -gt $hero.resourceMaximum -or $hero.resourceAttackedGain -gt $hero.resourceMaximum) {

            throw "Battle hero personal resource is invalid for $id."

        }

        $preset = @($growthPresets | Where-Object id -CEQ $hero.growthPresetId)

        if ($preset.Count -ne 1 -or $preset[0].nativeStars -ne $hero.baseStars -or

            $preset[0].heroClass -cne $hero.heroClass -or $preset[0].zodiac -cne $hero.zodiac) {

            throw "Battle hero growth preset does not match native stars, class and zodiac for $id."

        }

        $ranks = @(($awakeningByHero[$id] ?? @()) | Select-Object -ExpandProperty rank | Sort-Object)

        if (($ranks -join ',') -cne '1,2,3,4,5,6') {

            throw "Battle awakening rank set must be 1 through 6 exactly once for $id."

        }

        $ownedSkills = $skillsByHero[$id] ?? @()

        if ($id -ceq 'c2053' -and (
            @($ownedSkills | Where-Object { $_.id -ceq 'c2053.s7' -and $_.hidden }).Count -ne 1 -or
            @($effects | Where-Object { $_.skillId -ceq 'c2053.s5' -and $_.phase -ceq 'after_enemy_skill_barrier' -and $_.operation -ceq 'trigger_skill' -and $_.value -eq 7 }).Count -ne 1)) {
            throw 'The hidden barrier conversion must have its S5 activation.'
        }
        Confirm-BattleSkillVisibility -HeroId $id -Skills $ownedSkills -Enhancements $enhancements

        foreach ($skill in $ownedSkills) {

            $slot = [int]$skill.slot

            $key = "$id.s$slot"

            if ($skill.id -cne $key) { throw "Battle skill slot ID must be $key." }

            if ($skill.nameKey -cne "battle.skill.$key.name" -or $skill.descriptionKey -cne "battle.skill.$key.description" -or

                $skill.target -cnotin @('one_enemy','two_enemies','all_enemies','one_ally','one_other_ally','one_ally_including_dead','all_allies','self','passive')) {

                throw "Battle skill text or targeting is invalid for $key."

            }

            if ($skill.resourceCost -gt $hero.resourceMaximum -or

                $skill.resourceGain -gt $hero.resourceMaximum -or

                $skill.resourceGainWhenBuffed -gt $hero.resourceMaximum -or

                ($skill.resourceGainWhenBuffed -gt 0 -and $skill.resourceGainWhenBuffed -lt $skill.resourceGain) -or

                ($skill.target -ceq 'passive' -and ($skill.resourceCost -gt 0 -or $skill.resourceGain -gt 0 -or

                    $skill.resourceGainWhenBuffed -gt 0))) {

                throw "Battle skill personal resource is invalid for $key."

            }

            $burn = $skill.soulBurnKind

            $turns = $skill.soulBurnTurns

            if ($burn -cnotin @('none','reduce_cooldown','increase_damage','increase_damage_no_dual','enhance_effect','increase_healing','increase_healing_no_dual','extend_granted_buffs','extra_turn','refill_resource','ignore_resistance','maximum_hits','team_heal','increase_barrier','all_enemies','all_allies') -or

                (($skill.soulBurnCost -eq 0) -ne ($burn -ceq 'none')) -or

                (($turns -gt 0) -ne ($burn -cin @('reduce_cooldown','extend_granted_buffs'))) -or

                ($burn -ceq 'refill_resource' -and ($skill.resourceCost -le 0 -or $hero.resourceMaximum -eq 0)) -or

                ($burn -ceq 'reduce_cooldown' -and $turns -gt $skill.cooldownTurns) -or

                ($null -ne $skill.burnAttackRateBp -and $burn -cnotin @('increase_damage','increase_damage_no_dual')) -or

                ($burn -ceq 'increase_damage_no_dual' -and ($null -eq $skill.burnAttackRateBp -or $skill.slot -ne 1))) {

                throw "Battle skill soul burn is invalid for $key."

            }

            $skillEffects = $effectsBySkill[$key] ?? @()
            $hasDamageEffect = @($skillEffects | Where-Object operation -CEQ 'damage').Count -gt 0

            $coefficientSource = $sourceById[$key] ?? @()

            if ($hasDamageEffect -and ($null -eq $skill.attackRateBp -or $null -eq $skill.powerBp -or

                $coefficientSource.Count -ne 1 -or [string]::IsNullOrWhiteSpace($coefficientSource[0].attackRateBp) -or

                [string]::IsNullOrWhiteSpace($coefficientSource[0].powerBp))) {

                throw "Battle skill coefficient attackRateBp and powerBp are required for $key."

            }

            foreach ($property in @('attackRateBp','powerBp','casterHealthDamageBp','casterHealthHealBp','casterHealthBarrierBp','burnAttackRateBp',

                'casterDefenseBarrierBp','casterAttackBarrierBp','casterDefenseDamageBp','casterSpeedDamagePpm','burnSpeedDamagePpm',

                'casterHealthRatioDamageBp','damageAgainstBuffBp','defensePenetrationBp','stealthPenetrationBp','highestDefensePenetrationBp',

                'speedUpAttackRateBp','speedUpPowerBp')) {

                $coefficient = $skill.$property

                $limit = if ($property.EndsWith('PenetrationBp', [StringComparison]::OrdinalIgnoreCase)) { 10000 } else { 100000 }

                if ($null -ne $coefficient -and (($coefficient -lt 1 -and -not ($property -ceq 'attackRateBp' -and $coefficient -eq 0 -and ($skill.casterHealthDamageBp -gt 0 -or $skill.casterDefenseDamageBp -gt 0 -or ($key -ceq 'c1089.s3' -and @($skillEffects | Where-Object operation -CEQ 'borrow_highest_allied_attack').Count -eq 1)))) -or $coefficient -gt $limit)) {

                    throw "Battle skill coefficient $property is invalid for $key."

                }

            }

            if (($null -ne $skill.burnSpeedDamagePpm -and $burn -cne 'increase_damage') -or

                ([int]$skill.defensePenetrationBp + [int]$skill.stealthPenetrationBp + [int]$skill.highestDefensePenetrationBp -gt 10000) -or

                (($skill.aoeWhenBuffed -or $skill.aoeOutsideTurn) -and $skill.target -cne 'one_enemy')) {

                throw "Battle skill conditional modifiers are invalid for $key."

            }

        }

        $CharacterMessages | Where-Object key -CEQ $hero.nameKey

    }



    $displayedExclusive = @($effects | Where-Object status -CEQ 'Lovely' | Select-Object -First 1 -ExpandProperty status)
    if ('war_god_ally_death' -cin $effects.operation) { $displayedExclusive += 'WarGod' }

    Confirm-BattleOriginalText -Repo $Repo -Messages $messages -Skills $skills -Statuses ($beneficialStatuses + $harmfulStatuses + $displayedExclusive)

    foreach ($skill in $skills) {

        $program = @(($effectsBySkill[$skill.id] ?? @()) | Sort-Object order)
        foreach ($form in $script:BattleSourceForms.Keys.Where({ $_.StartsWith($skill.id + '.', [StringComparison]::Ordinal) })) {
            if ($form -cnotin $program.id) { throw "Missing fixed source operand $form." }
        }

        Confirm-BattleBatch06Program -Skill $skill -Program $program

        $passive = $skill.target -ceq 'passive'

        $triggersAttack = @($program | Where-Object phase -CEQ 'after_ally_attack').Count -gt 0

        $guardsAlly = @($program | Where-Object phase -CEQ 'after_ally_damaged').Count -gt 0

        $defeatEffects = @($program | Where-Object phase -CEQ 'after_any_unit_defeated')

        if ($defeatEffects.Count -gt 0 -and (-not $passive -or $skill.cooldownTurns -ne 1 -or

            ($defeatEffects.operation -join ',') -cne 'apply_status,readiness')) {

            throw "Grouped any-unit defeat requires one-turn passive cooldown and ordered buff and readiness for $($skill.id)."

        }

        $solCarrier = Confirm-BattleSolCarrier -Skill $skill -Program $program -Skills $skills -Effects $effects
        $release9Gate = switch -CaseSensitive ($skill.id) {
            'c4051.s6' { $skill.hidden -and $skill.cooldownTurns -eq 1 -and $program.Count -eq 1 -and $program[0].phase -ceq 'on_attacked_cleanse_once' }
            'c1089.s2' { $skill.cooldownTurns -eq 2 -and $program.Count -eq 2 -and $program[1].phase -ceq 'after_enemy_non_attack_trigger' }
            'c2053.s5' { $skill.hidden -and $skill.cooldownTurns -eq 2 -and $program.Count -eq 1 -and $program[0].phase -ceq 'after_enemy_skill_barrier' }
            default { $false }
        }
        $release11Gate = switch -CaseSensitive ($skill.id) {
            'c2042.s2' { $skill.cooldownTurns -eq 1 -and ($program.phase -join ',') -ceq 'on_team_debuffed,on_team_debuffed' }
            'c2065.s2' { $skill.cooldownTurns -eq 1 -and ($program.phase -join ',') -ceq 'passive,enemy_turn_end,enemy_turn_end,enemy_turn_end,enemy_turn_end' }
            'c2062.s2' { $skill.cooldownTurns -eq 1 -and ($program.phase -join ',') -ceq 'passive,after_unit_defeated' }
            'c2039.s2' { $skill.cooldownTurns -eq 4 -and ($program.phase -join ',') -ceq 'passive,passive,after_ally_defeated,after_ally_defeated,after_ally_defeated' }
            default { $false }
        }
        if ($skill.id -cin @('c2042.s2','c2065.s2','c2062.s2','c2039.s2') -and (-not $passive -or -not $release11Gate)) {
            throw "Grouped passive trigger or cooldown is invalid for $($skill.id)."
        }
        $release12Gate = switch -CaseSensitive ($skill.id) {
            'c1103.s2' { $skill.cooldownTurns -eq 2 -and ($program.phase -join ',') -ceq 'battle_start,after_enemy_non_attack_trigger' }
            'c2024.s2' { $skill.cooldownTurns -eq 5 -and ($program.phase -join ',') -ceq 'passive,passive,on_lethal_damage,on_lethal_damage' }
            'c2070.s2' { $skill.cooldownTurns -eq 1 -and ($program.phase -join ',') -ceq 'on_attacked,on_attacked' }
            default { $false }
        }
        if ($skill.id -cin @('c1103.s2','c2024.s2','c2070.s2') -and (-not $passive -or -not $release12Gate)) {
            throw "Invalid passive trigger sequence or cooldown for $($skill.id)."
        }
        if ($skill.id -ceq 'c3105.s2' -and (-not $passive -or $skill.cooldownTurns -ne 0 -or
            ($program.phase -join ',') -cne 'turn_end,turn_end')) {
            throw "Invalid turn-end passive for $($skill.id)."
        }
        $release14Gate = switch -CaseSensitive ($skill.id) {
            'c1104.s2' { $skill.cooldownTurns -eq 3 -and ($program.phase -join ',') -ceq 'damage_guard,passive,on_ally_attacked,after_counter' }
            'c5050.s2' { $skill.cooldownTurns -eq 1 -and ($program.phase -join ',') -ceq 'on_ally_attacked' }
            'c5004.s2' { $skill.cooldownTurns -eq 0 -and ($program.phase -join ',') -ceq 'damage_guard' }
            'c1112.s2' { $skill.cooldownTurns -eq 2 -and ($program.phase -join ',') -ceq 'passive,after_enemy_non_attack_trigger' }
            default { $false }
        }
        if ($skill.id -cin @('c1104.s2','c5050.s2','c5004.s2','c1112.s2') -and (-not $passive -or -not $release14Gate)) {
            throw "Invalid passive trigger sequence or cooldown for $($skill.id)."
        }
        if (($program.Count -eq 0 -and -not $solCarrier) -or ($passive -and

            ($skill.soulGain -ne 0 -or $skill.soulBurnCost -ne 0 -or ($skill.cooldownTurns -gt 0 -and -not $solCarrier -and -not $release9Gate -and -not $release11Gate -and -not $release12Gate -and -not $release14Gate -and -not $triggersAttack -and -not $guardsAlly -and -not $defeatEffects.Count -and -not @($program | Where-Object phase -CEQ 'after_enemy_skill').Count -and -not @($program | Where-Object phase -CEQ 'on_lethal_damage').Count -and -not @($program | Where-Object phase -CEQ 'on_defeated').Count -and -not @($program | Where-Object operation -CEQ 'cleanse_defense_proc').Count -and -not @($program | Where-Object operation -CEQ 'attacked_status_proc').Count -and -not @($program | Where-Object phase -CEQ 'on_attacked_ready').Count)))) {

            throw "Battle skill effect program or passive activation is invalid for $($skill.id)."

        }

        if (@($program | Where-Object operation -CEQ 'attacked_status_proc').Count -gt 0 -and

            ($skill.target -cne 'passive' -or $skill.cooldownTurns -ne 1)) { throw "Attacked status proc requires its one-turn passive cooldown for $($skill.id)." }

        $attackedGroup = @($program | Where-Object phase -CEQ 'on_attacked_ready')

        if ($attackedGroup.Count -gt 0 -and ($skill.target -cne 'passive' -or $skill.cooldownTurns -ne 1 -or

            $skill.casterAttackBarrierBp -ne 6000 -or $attackedGroup.Count -ne 2 -or

            ($attackedGroup.status -join ',') -cne 'AttackUp,Barrier')) {

            throw "Grouped attacked buffs require one-turn cooldown, original barrier coefficient and ordered pair for $($skill.id)."

        }

        $activeStages = @('before_attack','impact','after_hit','after_attack','after_ally_skill','battle_start','after_enemy_defeated')

        $passiveOperations = @{

            turn_start = @('cleanse','apply_status','reset_cooldown','heal_target_health','cleanse_debuffed_ally_group','random_enemy_status','heal','caster_health_barrier','heal_target_health_fixed')

            passive = @('passive_evasion','ally_evasion','missing_health_stats','enemy_evasion_reduction','passive_critical_chance','passive_critical_chance_fixed','passive_critical_resistance','passive_attack','passive_defense','reflect_on_critical','passive_attack_fixed','passive_critical_resistance_fixed','passive_effect_resistance_fixed','passive_dual_chance','healing_received_reduction','debuff_attack','debuff_speed','control_immunity','outgoing_lifesteal','passive_dual_chance_fixed')

            after_enemy_skill = @('trigger','cleanse','apply_status','reset_cooldown')

            after_enemy_non_attack = @('readiness')

            on_attacked_ready = @('apply_status')

            impact = @('damage_bonus')

            on_attacked = @('cleanse_defense_proc','cleanse','readiness','readiness_bonus','counterattack','cleanse_once_on_critical','cooldown_on_attacked','cooldown_on_critical','readiness_on_evasion','defense_on_attacked','defense_every_hits','attacked_status_proc','apply_status')

            damage_guard = @('damage_reduction','attack_damage_limit','immobilize_immunity','additional_damage_reduction')

            after_ally_attack = @('trigger','damage','apply_status','readiness','target_missing_health_damage_bonus')

            after_ally_damaged = @('trigger','awakened_cooldown_reduction','target_health_barrier','apply_status','cleanse','cleanse_all','readiness','readiness_single_ally','readiness_other_ally_attacked')

            counter_basic = @('damage','apply_status','reduce_readiness','grant_soul')

            after_caster_attack = @('readiness','stack_attack_momentum','stack_speed_momentum')

            after_caster_critical = @('apply_status','random_buff','random_buff_option','readiness')

            after_caster_kill = @('trigger','apply_status','damage','grant_soul')

            on_lethal_damage = @('life_floor','life_floor_once','apply_status','reset_cooldown','heal_target_health')

            on_defeated = @('self_revive','resource_gain','readiness_fixed')

            battle_start = @('apply_status','opening_attack_from_health')

            turn_end = @('apply_status','readiness_roll')

            after_ally_critical = @('critical_charge','readiness_fixed')

            on_critical_attacked = @('critical_counter_trigger')

            critical_counter = @('damage','caster_missing_health_damage_bonus','grant_soul')

            after_unit_defeated = @('death_growth','reduce_cooldown_ally_death','death_team_heal','death_readiness')

            after_any_unit_defeated = @('apply_status','readiness')

            on_evasion = @('reduce_third_cooldown','apply_status')

        }

        $activeOperations = @('damage','heal','lifesteal','injury','heal_target_health','target_health_barrier','dispel','cleanse','cleanse_all','apply_status','readiness','reduce_readiness','reduce_readiness_double','transfer_debuff',

            'extend_cooldown','reduce_cooldown','reset_cooldown','grant_extra_turn','dual_attack','repeat_if_status','damage_bonus','damage_bonus_per_debuff','critical_damage_bonus','defense_penetration','attack_rate_bonus','defense_rate_bonus','health_rate_bonus','burn_health_rate_bonus','burn_healing_rate_bonus','elemental_advantage',

            'target_health_rate_bonus','resource_gain','resource_spend_all','ignore_resistance_on_critical','ignore_resistance','presentation_from_slot','trigger_skill',

            'trigger_skill_no_soul','triggered_attack_rate_override','reduce_own_cooldown','revive','extend_buffs','cooldown_immune',

            'dispel_all','burn_effect_chance_bonus','attack_rate_override','caster_missing_health_damage_bonus',

            'damage_bonus_per_missing_target','readiness_fixed','highest_health_penetration','suppress_counter',

            'steal_buff','shorten_buffs','detonate','readiness_against_fire','target_missing_health_damage_bonus','extinction','kill_splash','team_lifesteal',

            'readiness_per_critical','readiness_per_target','readiness_per_status_applied','reduce_resource','random_status_after_transfer',

            'random_status_option','random_statuses','trigger_skill_own_turn','attack_splash',

            'missing_health_base_per_100000','normal_hit_only','guaranteed_critical','share_when_ready','spend_full_trigger',

            'no_extra_resource_gain','extra_attack_effect_chance','trigger_on_target_half','penetration_per_debuff',

            'repeat_random_spend','max_cooldowns','resource_nullifier','off_turn_readiness','off_turn_resource',

            'grant_soul','full_resource_damage_bonus','ready_evasion_counter','fixed_damage','caster_health_barrier',

            'damage_bonus_per_status','extend_debuffs','readiness_per_target_status','weighted_attack','aoe_if_status',

            'reduce_third_cooldown','opening_max_cooldown','ignore_damage_share','random_dual_attack_if_third_cooling',

            'stack_attack','caster_attack_barrier','trigger_readiness','attacker_scaled_damage','repeat_on_kill','level_barrier','spend_current_health',

            'balance_health','heal_caster_attack','hit_chance_bonus','burn_power_override','second_target_if_third_cooling','remove_status','reduce_debuff_durations','awakened_cooldown_reduction',

            'power_override','consume_cast_status','target_max_health_damage','targeted_damage_multiplier','transfer_debuff_all','debuff_extra_turn',

            'target_speed_damage_ppm','reduce_enemy_soul','effectiveness_bonus','ready_evasion','readiness_if_selected_status','force_dual_exclusive','shorten_then_apply',

            'skill_damage_enhancement_bp','injury_base_damage_bp','extend_cooldown_once','heal_target_health_fixed',

            'lowest_health_ally_lifesteal','trigger_random_for_each_critical','inherit_basic_skill_ranks')

        $lastPhase = 0

        $hasDamage = $false

        for ($index = 0; $index -lt $program.Count; $index++) {

            $effect = $program[$index]

            $order = $index + 1

            if (Confirm-BattleSourceEffect -Skill $skill -Effect $effect -Order $order) { continue }
            if (Confirm-BattleBatch08Effect -Skill $skill -Effect $effect) {

                if ($effect.order -ne $order -or $effect.id -cne "$($skill.id).$order") { throw "Invalid B08 source effect order: $($effect.id)." }

                continue

            }

            $phase = [array]::IndexOf($activeStages, $effect.phase)

            $operation = $effect.operation

            $specialtyReaction = ($skill.id -ceq 'c4041.s1' -and $effect.phase -ceq 'passive' -and

                $operation -cin @('fire_allied_attack_aura','fire_allied_effectiveness_aura')) -or

                ($skill.id -ceq 'c4025.s2' -and $effect.phase -cin @('on_light_ally_attacked','on_light_attacked','after_light_enemy_turn')) -or

                ($skill.id -ceq 'c4013.s1' -and $effect.phase -ceq 'on_attacked' -and $operation -ceq 'apply_status' -and

                $effect.status -ceq 'EvasionUp' -and $effect.recipient -ceq 'self' -and $effect.turns -eq 2 -and

                $effect.chanceBp -eq 1000 -and $effect.value -eq 5000 -and $effect.condition -ceq 'none')

            Confirm-BattleExtendedEffect -Effect $effect

            Confirm-BattleBatch07Effect -Skill $skill -Effect $effect -HasDamage $hasDamage

            $usesStatus = $operation -cin @('apply_status','repeat_if_status','random_buff_option','detonate','readiness_per_status_applied','random_status_option','damage_bonus_per_status','readiness_per_target_status','aoe_if_status','remove_status','defense_every_hits','attacked_status_proc','stack_attack_momentum','stack_speed_momentum','consume_cast_status','random_enemy_status','readiness_if_selected_status','shorten_then_apply')

            $isModifier = $operation -cin @('damage_bonus','damage_bonus_per_debuff','critical_damage_bonus','defense_penetration','attack_rate_bonus','defense_rate_bonus','health_rate_bonus','burn_health_rate_bonus','burn_healing_rate_bonus','elemental_advantage')

            $usesResourceThreshold = $isModifier -and $effect.condition -ceq 'caster_has_resource'

            if ($operation -ceq 'trigger_random_for_each_critical' -and

                @($skills | Where-Object { $_.heroId -ceq $skill.heroId -and $_.slot -eq $effect.value -and $_.hidden }).Count -ne 1) {

                throw "Random critical follow-up must use a hidden skill for $($effect.id)."

            }

            if (($operation -ceq 'guaranteed_critical' -and ($skill.alwaysCritical -or $effect.phase -cne 'impact' -or

                    $effect.recipient -cne 'self' -or $effect.value -ne 1 -or $effect.chanceBp -ne 10000 -or

                    $effect.condition -cne 'caster_skill_awakened')) -or

                ($operation -cin @('readiness_per_critical','readiness_per_target','readiness_per_status_applied') -and

                    ($effect.phase -cne 'after_attack' -or $effect.recipient -cne 'self' -or

                    $effect.chanceBp -ne 10000 -or $effect.value -lt 1 -or $effect.value -gt 10000)) -or

                ($operation -ceq 'reduce_resource' -and (($effect.phase -cne 'before_attack' -and -not

                    ($effect.phase -ceq 'after_attack' -and $effect.condition -ceq 'caster_own_turn' -and $hasDamage)) -or

                    $effect.recipient -cne 'targets' -or $effect.value -lt 1 -or $effect.value -gt 10000)) -or

                ($operation -ceq 'trigger_skill_own_turn' -and ($effect.phase -cne 'after_attack' -or

                    $effect.recipient -cne 'self' -or $effect.value -eq $skill.slot -or

                    @($skills | Where-Object { $_.heroId -ceq $skill.heroId -and $_.slot -eq $effect.value -and $_.target -cne 'passive' }).Count -ne 1)) -or

                ($operation -ceq 'life_floor_once' -and ($effect.recipient -cne 'self' -or

                    $effect.value -lt 1 -or $effect.value -gt 10000 -or $effect.chanceBp -ne 10000)) -or

                ($operation -ceq 'attack_splash' -and ($effect.phase -cne 'after_attack' -or

                    $effect.recipient -cne 'targets' -or $effect.value -le 0 -or -not $hasDamage))) {

                throw "Battle conditional effect arguments are invalid for $($effect.id)."

            }

            if ($operation -ceq 'trigger_readiness') {

                $followupGraph = ($skills | Where-Object { $_.heroId -ceq $skill.heroId -and $_.slot -eq $effect.turns }).presentationId

                if (!$followupGraph -or "battle.skill.$($skill.id).followup.$followupGraph.name" -cnotin $messages.key) {

                    throw "Missing original follow-up skill name or graph for $($effect.id)."

                }

            }

            if (($operation -ceq 'trigger_readiness' -and ($effect.phase -cne 'after_attack' -or $effect.recipient -cne 'self' -or

                    ($effect.value -lt 1 -or $effect.value -gt 10000) -or $effect.turns -notin (1..3))) -or

                ($operation -ceq 'stack_attack' -and ($effect.phase -cne 'after_attack' -or $effect.recipient -cne 'self' -or $effect.value -le 0 -or $effect.turns -le 0)) -or

                ($operation -ceq 'caster_attack_barrier' -and ($effect.phase -cne 'impact' -or $effect.value -le 0 -or $effect.turns -le 0))) {

                throw "Invalid skill follow-up, stat increase or barrier arguments for $($effect.id)."

            }

            $validPhase = if ($passive) {

                $effect.phase -cin $passiveOperations.Keys -and $operation -cin $passiveOperations[$effect.phase]

            } else {

                $specialtyReaction -or (($effect.phase -ceq 'battle_start' -or $phase -ge $lastPhase) -and

                    $operation -cin $activeOperations -and (-not $isModifier -or $effect.phase -ceq 'impact'))

            }

            if ($effect.order -ne $order -or $effect.id -cne "$($skill.id).$order" -or -not $validPhase -or

                $effect.recipient -cnotin @('targets','self','allies','other_allies','target_and_lowest_ally','highest_attack_other_ally','two_debuffed_allies','lowest_health_ally','lowest_two_health_allies','dead_allies','caster_and_targets','highest_attack_ally','enemies','attacker','random_ally','allies_except_selected') -or

                ($usesStatus -ne ($effect.status -cne 'none')) -or

                $effect.status -cnotin $validStatuses -or

                $effect.condition -cnotin @('none','recipient_health_above_half','recipient_is_hero','recipient_lower_attack','recipient_above_thirty_percent','recipient_low_thirty_awakened','recipient_low_thirty_unawakened','recipient_fire','caster_health_below_half','caster_health_at_least_half',

                    'caster_health_above_half','caster_health_at_most_half','unawakened_above_half_health','awakened_or_at_most_half_health','caster_has_resource','caster_buffed','recipient_buffed','recipient_debuffed_after_skill_awakening','recipient_health_at_most_half','single_target_attack',

                    'target_hit_critical','attack_critical','attack_critical_after_skill_awakening','attack_critical_unawakened','caster_indomitable',

                    'ally_suffered_critical','back_row_immobilized','other_ally_attacked_below_thirty_percent',

                    'caster_not_indomitable','caster_skill_awakened','caster_skill_not_awakened','target_readiness_drained','caster_health_below_three_quarters',

                    'caster_speed_buffed','caster_speed_buffed_after_skill_awakening','defeated_target','enemy_debuffed','resource_full','resource_not_full','resource_full_after_awakening',

                    'caster_buffed_non_dual','caster_buffed_non_dual_burn','caster_at_least_three_buffs','caster_fewer_than_three_buffs',

                    'recipient_bleeding','recipient_stunned','caster_enraged','recipient_magic_nail','caster_has_vigor','recipient_bound','self_attacked_at_half','self_attacked_debuffed','enemy_has_frostbite','recipient_not_elite_or_boss','awakened_recipient_debuffed','ally_poisoned','awakened_kill','unawakened_kill','caster_idol','caster_not_idol','caster_invincible','caster_invincible_awakened','soul_burn','no_soul_burn','basic_or_ultimate_kill','recipient_started_alive','recipient_started_dead','caster_stealthed','caster_debuff_free','recipient_at_most_thirty_percent','attack_hit','dual_attack','not_dual_attack','dual_attack_awakened','caster_not_speed_buffed','battle_pvp','all_target_attack','other_ally_defeated','recipient_started_below_half','recipient_started_debuffed','other_ally_attacked',

                    'caster_lovely','caster_own_turn','caster_own_turn_recipient_light','caster_own_turn_recipient_not_light','recipient_light',

                    'recipient_not_fire','recipient_not_caster','team_all_fire','caster_skill_awakened_recipient_fire',

                    'caster_skill_awakened_recipient_not_fire','caster_skill_not_awakened_recipient_fire','caster_skill_not_awakened_recipient_not_fire',

                    'caster_resistance_at_least_two_hundred_percent','caster_health_at_least_9999_bp','caster_health_below_9999_bp','caster_started_kiris_focus','caster_not_started_kiris_focus','recipient_started_asleep','recipient_started_asleep_unawakened','recipient_started_asleep_awakened','caster_health_at_least_eighty_percent') -or

                $effect.chanceBonusStatus -cnotin @('none','AttackDown','Lovely') -or

                (($effect.chanceBonusStatus -ceq 'none') -ne ($effect.chanceBonusBp -eq 0)) -or

                ($operation -cin @('cleanse','dispel','reduce_readiness','reduce_readiness_double','transfer_debuff','extend_cooldown') -and $effect.value -le 0) -or

                ($operation -cin @('extend_cooldown','extend_cooldown_once','transfer_debuff') -and $effect.value -gt 4) -or

                ($operation -cin @('reduce_readiness_double','transfer_debuff') -and

                    ($effect.phase -cne 'after_hit' -or $effect.recipient -cne 'targets')) -or

                ($effect.condition -ceq 'target_readiness_drained' -and

                    ($effect.phase -cne 'after_hit' -or $effect.recipient -cne 'targets')) -or

                (($effect.turns -gt 0) -ne ($operation -cin @('apply_status','target_health_barrier','random_buff_option','random_status_option','weighted_attack','caster_health_barrier','readiness_per_target_status','stack_attack','caster_attack_barrier','trigger_readiness','repeat_on_kill','level_barrier','critical_charge','death_growth','defense_on_attacked','defense_every_hits','attacked_status_proc','stack_attack_momentum','stack_speed_momentum','random_enemy_status','shorten_then_apply') -or $usesResourceThreshold)) -or

                ($effect.phase -ceq 'after_hit' -and -not $hasDamage) -or

                ($operation -ceq 'damage' -and ($null -eq $skill.attackRateBp -or $null -eq $skill.powerBp)) -or

                ($operation -ceq 'heal' -and $null -eq $skill.casterHealthHealBp) -or

                ($operation -cin @('heal_target_health','target_health_barrier') -and

                    ($effect.value -lt 1 -or $effect.value -gt 10000 -or $effect.chanceBp -ne 10000)) -or

                ($effect.status -ceq 'Barrier' -and

                    @(@($skill.casterHealthBarrierBp,$skill.casterDefenseBarrierBp,$skill.casterAttackBarrierBp) |

                        Where-Object { $null -ne $_ }).Count -ne 1)) {

                throw "Battle skill effect sequence or arguments are invalid for $($effect.id)."

            }

            $lifecycle = $effect.phase -cin @('battle_start','turn_end')

            if (($isModifier -and ($effect.recipient -cne 'self' -or $effect.chanceBp -ne 10000 -or

                    $effect.value -lt 1 -or $effect.value -gt $(if ($operation -ceq 'damage_bonus' -and $effect.condition -ceq 'recipient_at_most_thirty_percent') { 30000 } else { 10000 }) -or

                    ($effect.condition -cnotin @('caster_buffed','caster_has_resource') -and

                        -not ($operation -ceq 'damage_bonus' -and $effect.condition -cin @('recipient_debuffed_after_skill_awakening','caster_enraged','recipient_magic_nail','recipient_at_most_thirty_percent')) -and

                        -not ($operation -ceq 'damage_bonus' -and $effect.condition -ceq 'none' -and $skill.id -cin @('c4013.s1','c4013.s2')) -and

                        -not ($operation -cin @('critical_damage_bonus','damage_bonus_per_debuff','burn_healing_rate_bonus') -and $effect.condition -ceq 'none') -and

                        -not ($operation -ceq 'damage_bonus_per_debuff' -and $effect.condition -ceq 'caster_skill_awakened') -and

                        -not ($operation -ceq 'elemental_advantage' -and $effect.condition -cin @('none','caster_speed_buffed_after_skill_awakening','caster_skill_awakened')) -and

                        -not ($operation -ceq 'defense_penetration' -and $effect.condition -cin @('no_soul_burn','caster_invincible','caster_invincible_awakened','recipient_stunned','caster_resistance_at_least_two_hundred_percent')) -and

                        -not ($operation -cin @('attack_rate_bonus','defense_rate_bonus') -and

                            $effect.condition -cin @('caster_indomitable','caster_health_below_three_quarters','resource_full')) -and

                        -not ($operation -ceq 'attack_rate_bonus' -and $effect.condition -ceq 'caster_skill_awakened') -and

                        -not ($operation -cin @('health_rate_bonus','burn_health_rate_bonus') -and

                            $effect.condition -cin @('none','caster_health_below_three_quarters'))))) -or

                ($operation -ceq 'burn_health_rate_bonus' -and $skill.soulBurnKind -cne 'increase_damage') -or

                ($operation -ceq 'burn_healing_rate_bonus' -and $skill.soulBurnKind -cnotin @('increase_healing','increase_healing_no_dual')) -or

                ($operation -ceq 'lifesteal' -and ($effect.phase -cne 'after_attack' -or $effect.recipient -cne 'self' -or

                    $effect.chanceBp -ne 10000 -or $effect.value -lt 1 -or $effect.value -gt 10000 -or -not $hasDamage)) -or

                ($operation -ceq 'injury' -and (($effect.phase -cne 'after_hit' -and -not ($effect.phase -ceq 'after_attack' -and $effect.condition -ceq 'battle_pvp')) -or $effect.recipient -cne 'targets' -or

                    $effect.chanceBp -ne 10000 -or $effect.value -lt 1 -or $effect.value -gt 5000)) -or

                ($operation -ceq 'opening_attack_from_health' -and ($effect.condition -cne 'none' -or

                    $effect.value -lt 1 -or $effect.value -gt 10000)) -or

                ($operation -ceq 'cleanse_once_on_critical' -and ($effect.chanceBp -ne 10000 -or

                    $effect.value -ne 1 -or $effect.condition -cne 'none' -or $effect.chanceBonusBp -ne 0)) -or

                ($operation -ceq 'cleanse_all' -and ($effect.value -ne 0 -or $effect.chanceBp -ne 10000)) -or

                ($operation -ceq 'readiness_bonus' -and ($effect.chanceBp -ne 10000 -or $effect.value -le 0)) -or

                ($effect.condition -ceq 'target_hit_critical' -and

                    ($effect.phase -cne 'after_hit' -or $effect.recipient -cne 'targets')) -or

                ($effect.condition -cin @('attack_critical','attack_critical_after_skill_awakening','attack_critical_unawakened') -and

                    ($effect.phase -cne 'after_attack' -or $effect.recipient -cne 'self' -or -not $hasDamage)) -or

                ($operation -ceq 'reduce_cooldown' -and ($effect.phase -cnotin @('impact','after_attack') -or

                    $effect.recipient -cnotin @('self','targets','allies','other_allies') -or $effect.value -lt 1 -or $effect.value -gt 99 -or $effect.chanceBp -ne 10000)) -or

                ($operation -ceq 'grant_extra_turn' -and ($effect.phase -cne 'after_attack' -or

                    $effect.recipient -cne 'self' -or $effect.value -ne 0 -or $effect.chanceBp -ne 10000)) -or

                ($operation -ceq 'reset_cooldown' -and ($effect.phase -cnotin @('after_attack','on_lethal_damage','after_enemy_skill','turn_start') -or

                    $effect.recipient -cne 'self' -or $effect.chanceBp -ne 10000 -or

                    @($skills | Where-Object { $_.heroId -ceq $skill.heroId -and $_.slot -eq $effect.value -and

                        ($_.id -cne $skill.id -or $effect.condition -cin @('defeated_target','resource_full_after_awakening')) -and $_.cooldownTurns -gt 0 }).Count -ne 1)) -or

                ($effect.phase -ceq 'after_ally_skill' -and ($passive -or $skill.cooldownTurns -le 0 -or

                    $operation -cne 'readiness' -or $effect.recipient -cne 'self' -or $effect.chanceBp -ne 10000 -or

                    $effect.value -le 0 -or $effect.condition -cnotin @('none','enemy_debuffed'))) -or

                ($effect.condition -ceq 'enemy_debuffed' -and $effect.phase -cne 'after_ally_skill') -or

                ($effect.condition -ceq 'defeated_target' -and

                    ($operation -cnotin @('grant_extra_turn','reset_cooldown','extend_buffs','kill_splash','grant_soul','readiness_fixed','apply_status','reduce_readiness') -or -not $hasDamage)) -or

                ($effect.status -ceq 'Poison' -and $effect.value -ne 500) -or

                ($effect.condition -ceq 'caster_speed_buffed' -and

                    ($effect.phase -cne 'after_hit' -or (-not $skill.speedUpPresentationId -and

                        -not ($operation -ceq 'apply_status' -and $effect.recipient -ceq 'targets' -and $effect.status -cin $harmfulStatuses)))) -or

                ($effect.phase -ceq 'after_caster_critical' -and

                    ($effect.recipient -cnotin @('self','other_allies') -or $effect.condition -cne 'none' -or $effect.chanceBonusBp -ne 0 -or

                    ($operation -cnotin @('random_buff','readiness') -and ($effect.chanceBp -ne 10000 -or $effect.status -cnotin $beneficialStatuses)))) -or

                ($operation -ceq 'damage_reduction' -and ($effect.recipient -cnotin @('self','allies') -or

                    $effect.chanceBp -ne 10000 -or $effect.value -lt 1 -or $effect.value -gt 10000 -or

                    $effect.condition -cnotin @('none','recipient_buffed','single_target_attack','all_target_attack'))) -or

                ($operation -ceq 'counterattack' -and ($effect.recipient -cne 'self' -or $effect.value -ne 0)) -or

                ($operation -ceq 'trigger' -and $effect.phase -ceq 'after_ally_attack' -and ($order -ne 1 -or $effect.recipient -cne 'targets' -or

                    $effect.chanceBp -ne 10000 -or $effect.value -ne 0 -or $effect.chanceBonusBp -ne 0 -or

                    $effect.condition -cnotin @('none','recipient_health_at_most_half','other_ally_attacked_below_thirty_percent'))) -or

                ($operation -ceq 'trigger' -and $effect.phase -ceq 'after_ally_damaged' -and

                    ($effect -ne @($program | Where-Object phase -CEQ 'after_ally_damaged')[0] -or

                    ($effect.recipient -ceq 'self') -ne ($effect.condition -cin @('self_attacked_at_half','self_attacked_debuffed')) -or

                    $effect.recipient -cnotin @('self','targets') -or

                    $effect.condition -cnotin @('recipient_health_at_most_half','ally_suffered_critical','back_row_immobilized','self_attacked_at_half','self_attacked_debuffed'))) -or

                ($operation -ceq 'attack_damage_limit' -and ($effect.value -lt 1 -or $effect.value -gt 10000 -or $effect.recipient -cne 'self')) -or

                ($lifecycle -and (($effect.chanceBp -ne 10000 -and -not ($effect.phase -ceq 'turn_end' -and ($operation -ceq 'readiness_roll' -or ($operation -ceq 'apply_status' -and $effect.condition -ceq 'caster_debuff_free')))) -or ($operation -ceq 'apply_status' -and $effect.status -cnotin $beneficialStatuses) -or

                    $effect.chanceBonusBp -ne 0)) -or

                (($lifecycle -or $effect.phase -ceq 'on_attacked') -and $effect.recipient -cne 'self' -and

                    -not ($effect.phase -ceq 'on_attacked' -and (($operation -ceq 'readiness' -and $effect.recipient -ceq 'allies') -or ($operation -ceq 'apply_status' -and $effect.recipient -ceq 'attacker')))) -or

                ($triggersAttack -and $operation -ceq 'damage' -and $effect.recipient -cne 'targets')) {

                throw "Battle triggered effect arguments are invalid for $($effect.id)."

            }

            $newArgumentError = switch ($operation) {

                'balance_health' { $effect.phase -cne 'impact' -or $effect.recipient -cne 'targets' -or $skill.target -cne 'one_ally' -or $effect.value -ne 0 -or $effect.condition -cne 'none' -or $effect.chanceBp -ne 10000 }

                'heal_caster_attack' {

                    $dinggo = $skill.id -ceq 'c2021.s3' -and $effect.phase -ceq 'impact' -and

                        $effect.recipient -ceq 'caster_and_targets' -and $effect.value -eq 20000 -and $effect.condition -ceq 'none'

                    $ordinary = (($effect.phase -ceq 'after_attack' -and ($effect.recipient -ceq 'allies' -or

                        ($skill.id -ceq 'c4035.s1' -and $effect.recipient -ceq 'self'))) -or

                        ($effect.phase -ceq 'impact' -and ($effect.recipient -ceq 'targets' -or

                         ($effect.recipient -ceq 'allies' -and ($skill.target -ceq 'all_allies' -or $skill.id -ceq 'c4041.s3'))))) -and

                        $effect.value -gt 0 -and $effect.value -le 10000

                    (-not ($dinggo -or $ordinary)) -or $effect.chanceBp -ne 10000

                }

                'hit_chance_bonus' { $effect.phase -cne 'impact' -or $effect.recipient -cne 'self' -or $effect.value -lt 1 -or $effect.value -gt 10000 -or $effect.condition -cne 'caster_skill_awakened' -or $effect.chanceBp -ne 10000 }

                'burn_power_override' { $effect.phase -cne 'impact' -or $effect.recipient -cne 'self' -or $effect.value -lt 1 -or $effect.value -gt 100000 -or $skill.soulBurnKind -cne 'increase_damage' -or $effect.condition -cne 'none' -or $effect.chanceBp -ne 10000 }

                'second_target_if_third_cooling' { $effect.phase -cne 'impact' -or $effect.recipient -cne 'self' -or $effect.value -ne 1 -or $skill.target -cne 'one_enemy' -or $skill.slot -ne 1 -or $effect.condition -cne 'none' -or $effect.chanceBp -ne 10000 }

                'remove_status' { $effect.phase -cne 'after_attack' -or $effect.recipient -cne 'self' -or $effect.status -cne 'CriticalCharge' -or $effect.value -ne 0 -or $effect.condition -cne 'none' -or $effect.chanceBp -ne 10000 }

                'cleanse_defense_proc' { $effect.phase -cne 'on_attacked' -or $effect.recipient -cne 'self' -or $effect.value -ne 5000 -or $effect.condition -cne 'none' -or $skill.cooldownTurns -ne 1 }

                'passive_critical_chance_fixed' { $effect.phase -cne 'passive' -or $effect.recipient -cne 'self' -or $effect.value -lt 1 -or $effect.value -gt 10000 -or $effect.condition -cne 'none' -or $effect.chanceBp -ne 10000 }

                'critical_charge' { $effect.phase -cne 'after_ally_critical' -or $effect.recipient -cne 'self' -or $effect.turns -ne 99 -or $effect.value -lt 1 -or $effect.value -gt 10000 -or $effect.condition -cne 'none' -or $effect.chanceBp -ne 10000 }

                'death_growth' { $effect.phase -cne 'after_unit_defeated' -or $effect.recipient -cne 'self' -or $effect.turns -ne 5 -or $effect.value -lt 1 -or $effect.value -gt 10000 -or $effect.condition -cne 'none' -or $effect.chanceBp -ne 10000 }

                'critical_counter_trigger' { $effect.phase -cne 'on_critical_attacked' -or $effect.recipient -cne 'self' -or $effect.value -ne 0 -or $effect.condition -cne 'none' -or $effect.chanceBp -ne 10000 }

                default { $false }

            }

            if (($effect.condition -ceq 'recipient_started_debuffed' -and $effect.recipient -ceq 'allies' -and $skill.target -cne 'all_allies') -or

                ($effect.condition -ceq 'battle_pvp' -and $operation -cnotin @('injury','additional_damage_reduction')) -or

                ($effect.condition -ceq 'attack_hit' -and -not (

                    ($effect.phase -ceq 'after_caster_attack' -and $operation -ceq 'readiness') -or

                    ($effect.phase -ceq 'after_attack' -and $operation -ceq 'readiness_fixed' -and $effect.recipient -ceq 'self' -and $hasDamage))) -or

                ($effect.condition -ceq 'caster_not_speed_buffed' -and ($effect.phase -cne 'after_hit' -or

                    $operation -cne 'apply_status' -or $effect.recipient -cne 'targets' -or $effect.status -cnotin $harmfulStatuses)) -or

                ($effect.condition -cin @('dual_attack','not_dual_attack','dual_attack_awakened') -and

                    -not ($effect.phase -ceq 'after_caster_attack' -and $operation -ceq 'readiness') -and

                    -not ($effect.phase -cin @('after_hit','after_attack') -and $operation -ceq 'apply_status' -and $hasDamage))) {

                throw "Battle attack-origin or mode condition is invalid for $($effect.id)."

            }

            if ($newArgumentError -or

                ($effect.status -cin @('CriticalCharge','DeathGrowth') -and $operation -cne 'remove_status') -or

                ($effect.turns -gt 30 -and -not ($operation -ceq 'critical_charge' -and $effect.turns -eq 99)) -or

                ($effect.condition -cin @('recipient_started_alive','recipient_started_dead') -and

                    ($operation -cne 'apply_status' -or $skill.target -cne 'one_ally_including_dead' -or $effect.phase -cne 'impact' -or $effect.recipient -cne 'targets')) -or

                ($effect.condition -ceq 'caster_debuff_free' -and ($operation -cne 'apply_status' -or $effect.phase -cnotin @('turn_start','turn_end') -or $effect.recipient -cne 'self')) -or

                ($effect.status -ceq 'Phantom' -and ($operation -cne 'apply_status' -or $effect.phase -cne 'battle_start' -or $effect.turns -ne 1 -or $effect.value -ne 0 -or $effect.chanceBp -ne 10000)) -or

                ($effect.status -ceq 'WeaknessExploit' -and ($operation -cne 'apply_status' -or $effect.turns -ne 1 -or $effect.value -ne 2000 -or $effect.chanceBp -ne 10000))) {

                throw "Battle source-derived effect arguments are invalid for $($effect.id)."

            }

            if ($effect.phase -cne 'battle_start' -and -not $specialtyReaction) { $lastPhase = $phase }

            $hasDamage = $hasDamage -or $operation -ceq 'damage'

        }

        if ($skill.soulBurnKind -cin @('increase_healing','increase_healing_no_dual') -and

            @($program | Where-Object { $_.operation -cin @('heal','heal_target_health') }).Count -eq 0) {

            throw "Battle healing Soul Burn requires a healing effect for $($skill.id)."

        }

        if ($triggersAttack -and ($program[0].operation -cne 'trigger' -or -not $hasDamage)) {

            throw "Passive attack requires a trigger and a damage effect for $($skill.id)."

        }

        if ($guardsAlly) {

            $guardEffects = @($program | Where-Object phase -CEQ 'after_ally_damaged')

            $directReadiness = @($guardEffects | Where-Object { $_.operation -cin @('readiness_single_ally','readiness_other_ally_attacked') })

            if ($directReadiness.Count -gt 0) {

                if ($directReadiness.Count -ne 1 -or $guardEffects.Count -ne 1) {

                    throw "Direct ally-readiness cannot mix legacy guard effects for $($skill.id)."

                }

            } elseif (@($guardEffects | Where-Object operation -CEQ 'trigger').Count -ne 1) {

                throw "Ally protection requires exactly one activation condition for $($skill.id)."

            }

        }

        $criticalBranch = $skill.id -ceq 'c3093.s1'
        if (($skill.alternatePresentationStatus -ceq 'RandomCriticalRoll') -ne $criticalBranch -or
            ($criticalBranch -and ($skill.alternatePresentationId -cne 'c_ains_skill_02' -or
                $skill.alternateNameKey -cne "battle.skill.$($skill.id).alternate.name" -or
                $skill.alternateDescriptionKey -cne "battle.skill.$($skill.id).alternate.description" -or
                $skill.alternateIconAsset -cne $skill.iconAsset -or $skill.attackRateBp -ne 7000 -or $program.Count -ne 3))) {
            throw "Invalid alternate critical attack for $($skill.id)."
        }

        $weighted = @($program | Where-Object operation -CEQ 'weighted_attack' | Sort-Object turns)

        if (($skill.alternatePresentationStatus -ceq 'RandomMiddleRoll') -ne ($weighted.Count -gt 0) -or

            ($weighted.Count -gt 0 -and (($weighted.turns -join ',') -cne '1,2,3' -or

                ($weighted | Measure-Object chanceBp -Sum).Sum -ne 10000 -or $skill.soulBurnKind -cne 'maximum_hits' -or

                -not $skill.burnPresentationId -or $skill.burnPresentationId -ceq $skill.alternatePresentationId))) {

            throw "Invalid weighted attack stages or presentation graphs for $($skill.id)."

        }

        $repeats = @($program | Where-Object operation -CEQ 'repeat_on_kill')

        for ($index = 0; $index -lt $repeats.Count; $index++) {

            $repeat = $repeats[$index]

            if ($repeat.phase -cne 'after_attack' -or $repeat.recipient -cne 'self' -or -not $hasDamage -or

                $repeat.turns -ne $index + 1 -or $repeat.value -le 0 -or $repeat.chanceBp -ne 10000) {

                throw "Invalid follow-up attack stage for $($repeat.id)."

            }

        }

        $randomBuffs = @($program | Where-Object operation -CEQ 'random_buff')

        $randomBuffOptions = @($program | Where-Object operation -CEQ 'random_buff_option')

        if ($randomBuffs.Count -gt 1 -or (($randomBuffs.Count -eq 1) -ne ($randomBuffOptions.Count -gt 0)) -or

            @($randomBuffOptions.status | Sort-Object -Unique).Count -ne $randomBuffOptions.Count) {

            throw "Battle critical passive has an invalid random buff pool for $($skill.id)."

        }

        $steps = @(($enhancementsBySkill[$skill.id] ?? @()) | Sort-Object step)

        $pools = @($program | Where-Object { $_.operation -cin @('random_statuses','random_status_after_transfer') })

        $options = @($program | Where-Object operation -CEQ 'random_status_option')

        if (($pools.Count -gt 0) -ne ($options.Count -gt 0) -or

            @($options.status | Sort-Object -Unique).Count -ne $options.Count) {

            throw "Battle random status pool requires distinct options for $($skill.id)."

        }

        foreach ($pool in $pools) {

            if ($pool.value -lt 1 -or $pool.value -gt $options.Count -or

                @($options | Where-Object { $_.recipient -cne $pool.recipient -or $_.phase -cne $pool.phase }).Count -or

                ($pool.operation -ceq 'random_status_after_transfer' -and

                    @($program | Where-Object { $_.operation -ceq 'transfer_debuff' -and $_.order -lt $pool.order }).Count -ne 1)) {

                throw "Battle random status selection is invalid for $($pool.id)."

            }

        }

        if (-not $passive -and -not $skill.hidden -and $steps.Count -eq 0) { throw "Battle skill enhancement steps missing for $($skill.id)." }

        $cooldown = [int]$skill.cooldownTurns

        $resourceCost = [int]$skill.resourceCost

        for ($index = 0; $index -lt $steps.Count; $index++) {

            $row = $steps[$index]

            Confirm-BattleBatch06Enhancement -Skill $skill -Program $program -Enhancement $row

            $step = $index + 1

            if ($row.step -ne $step -or $row.id -cne "$($skill.id).e$step" -or

                $row.kind -cnotin @('damage_bp','healing_bp','effect_chance_bp','debuff_chance_bp','cooldown_turns','readiness_bp','soul_gain','counter_chance_bp','barrier_bp','barrier_multiplier_bp','damage_limit_reduction_bp','resource_cost','resource_gain','passive_stat_bp','healing_and_readiness_bp')) {

                throw "Battle skill enhancement sequence is invalid for $($skill.id)."

            }

            if ($row.kind -ceq 'debuff_chance_bp' -and ($row.value -le 0 -or $row.value -gt 10000 -or

                -not @($program | Where-Object { $_.operation -ceq 'apply_status' -and $_.status -cin $harmfulStatuses }).Count)) {

                throw "Battle debuff enhancement has no matching debuff or invalid chance for $($row.id)."

            }

            if (($row.kind -ceq 'resource_gain' -and ($skill.resourceGain -le 0 -or $row.value -le 0)) -or

                ($row.kind -ceq 'counter_chance_bp' -and -not @($program | Where-Object operation -CEQ 'counterattack').Count) -or

                ($row.kind -ceq 'damage_limit_reduction_bp' -and -not @($program | Where-Object operation -CEQ 'attack_damage_limit').Count) -or

                ($row.kind -cin @('barrier_bp','barrier_multiplier_bp') -and
                    -not ($skill.id -ceq 'c1104.s2' -and $row.kind -ceq 'barrier_multiplier_bp' -and
                        @($program | Where-Object { $_.operation -ceq 'trigger_hidden' -and $_.value -eq 4 }).Count -eq 1 -and
                        @($effectsBySkill['c1104.s4'] | Where-Object { $_.operation -ceq 'inherit_skill_ranks' -and $_.value -eq 2 }).Count -eq 1 -and
                        @($effectsBySkill['c1104.s4'] | Where-Object operation -CEQ 'caster_health_barrier').Count -eq 1) -and
                    -not ($skill.id -ceq 'c1089.s2' -and $row.kind -ceq 'barrier_bp' -and
                        @($effects | Where-Object { $_.skillId -ceq 'c1089.s4' -and $_.operation -ceq 'inherit_skill_ranks' -and $_.value -eq 2 }).Count -eq 1 -and
                        @($effects | Where-Object { $_.skillId -ceq 'c1089.s4' -and $_.status -ceq 'Barrier' }).Count -eq 1) -and -not @($program | Where-Object { $_.status -ceq 'Barrier' -or $_.operation -cin @('target_health_barrier','caster_health_barrier','caster_attack_barrier','team_barrier_on_area') }).Count)) {

                throw "Battle enhancement has no matching effect for $($row.id)."

            }

            if ($row.kind -ceq 'resource_cost') {

                $resourceCost -= $row.value

                if ($row.value -le 0 -or $resourceCost -lt 0) { throw "Battle skill enhancement has invalid resource cost for $($skill.id)." }

            }

            if ($row.kind -ceq 'cooldown_turns') {

                if ($row.value -le 0) {

                    throw "Battle cooldown enhancement must have a positive reduction for $($row.id)."

                }

                $cooldown -= $row.value

                if ($cooldown -lt 0) { throw "Battle skill enhancement reduces cooldown below zero for $($skill.id)." }

            }

        }

    }



    $runtime = [ordered]@{

        schemaVersion = 2

        heroes = $heroes

        growthPresets = $growthPresets

        awakeningSteps = $awakeningSteps

        specialties = $specialties

        skills = $skills

        effects = $effects

        enhancements = $enhancements

        messages = @($messages) + @($heroNames)

    }

    return $runtime
}

function Confirm-BattleImportedArt {
    param([string]$Repo, $Runtime, $CharacterCatalog)
    $iconDir = 'Assets/Game/Modules/BattleScene/Res/Textures/Hud/Skills'
    $skillSource = Get-Content -LiteralPath (Resolve-NamePath -Path (Join-Path $Repo 'Config/BattleText/original-zhs.json')) -Raw -Encoding UTF8 | ConvertFrom-Json
    $messages = $Runtime.messages
    $beneficialStatuses = $script:BattleBeneficialStatuses
    $harmfulStatuses = $script:BattleHarmfulStatuses
    foreach ($hero in $Runtime.heroes) {
        $id = $hero.id
        $imported = @($CharacterCatalog.characters | Where-Object id -CEQ $id)

        if ($imported.Count -ne 1 -or $imported[0].displayNameKey -cne $hero.nameKey) {

            throw "Battle hero must match an imported character and its name key: $id."

        }

        $ownedSkills = @($Runtime.skills | Where-Object heroId -CEQ $id)
        foreach ($skill in $ownedSkills) {
            $slot = [int]$skill.slot
            $key = $skill.id
            $namedGraph = @($imported[0].skills | Where-Object id -CEQ $skill.presentationId)

            $missingPassiveGraph = $skill.target -ceq 'passive' -and -not $skill.presentationId

            $binding = $imported[0].PSObject.Properties['publicPrimaryGraphs']

            if ($binding -and -not $skill.hidden) {

                $nativeSlot = $binding.Value.PSObject.Properties[[string]$slot]

                $expectedGraph = if ($nativeSlot) { [string]$nativeSlot.Value } else { '' }

                if ([string]$skill.presentationId -cne $expectedGraph -or

                    ($expectedGraph -and $namedGraph.Count -ne 1)) {

                    throw "Battle skill presentation does not match the imported graph for $key."

                }

            } else {

                $graphSlot = @($ownedSkills | Where-Object { $_.slot -le $slot -and $_.presentationId }).Count - 1

                if ($skill.hidden -and -not $missingPassiveGraph -and $namedGraph.Count -ne 1) { throw "Missing original hidden follow-up graph for $key." }

                if (-not $skill.hidden -and -not $missingPassiveGraph -and ($namedGraph.Count -ne 1 -or $graphSlot -lt 0 -or

                    $graphSlot -ge @($imported[0].skills).Count -or $imported[0].skills[$graphSlot].id -cne $skill.presentationId)) {

                    throw "Battle skill presentation does not match the imported graph for $key."

                }

            }

            $sourceIcon = [string]$skillSource.entries.PSObject.Properties[$skill.nameKey].Value.sourceIcon

            if ($sourceIcon -cnotmatch '\A[a-z0-9_]+\z' -or $skill.iconAsset -cne "$iconDir/$sourceIcon.png" -or

                -not (Test-Path -LiteralPath (Resolve-NamePath -Path (Join-Path $Repo $skill.iconAsset)) -PathType Leaf)) {

                throw "Battle skill icon does not match the imported asset for $key."

            }

            if ($skill.alternatePresentationStatus -or $skill.alternatePresentationId) {

                if ($skill.alternatePresentationStatus -cnotin ($beneficialStatuses + $harmfulStatuses + @('RandomMiddleRoll','RandomCriticalRoll')) -or $skill.target -ceq 'passive' -or

                    $skill.alternatePresentationId -ceq $skill.presentationId -or

                    $skill.alternatePresentationId -cnotin $imported[0].skills.id) {

                    throw "Invalid status-dependent skill presentation for $key."

                }

            }

            if ($skill.alternateNameKey -or $skill.alternateDescriptionKey -or $skill.alternateIconAsset) {

                if ($skill.alternatePresentationStatus -cnotin ($beneficialStatuses + @('RandomCriticalRoll')) -or

                    $skill.alternateNameKey -cnotin $messages.key -or $skill.alternateDescriptionKey -cnotin $messages.key -or

                    $skill.alternateIconAsset -cnotmatch ('^' + [regex]::Escape($iconDir) + '/sk_' + $id + '_[0-9_]+\.png$') -or

                    -not (Test-Path -LiteralPath (Resolve-NamePath -Path (Join-Path $Repo $skill.alternateIconAsset)) -PathType Leaf)) {

                    throw "Invalid alternate skill HUD for $key."

                }

            }

            $hasVariant = -not [string]::IsNullOrWhiteSpace($skill.speedUpPresentationId)

            if ($hasVariant) {

                if ($skill.target -ceq 'passive' -or $skill.speedUpPresentationId -ceq $skill.presentationId -or

                    $skill.speedUpPresentationId -cnotin $imported[0].skills.id -or

                    $skill.speedUpIconAsset -cnotmatch ('\A' + [regex]::Escape($iconDir) + '/sk_' + $id + '_[0-9]+\.png\z') -or

                    -not (Test-Path -LiteralPath (Resolve-NamePath -Path (Join-Path $Repo $skill.speedUpIconAsset)) -PathType Leaf) -or

                    $null -eq $skill.speedUpAttackRateBp -or $null -eq $skill.speedUpPowerBp -or

                    [string]::IsNullOrWhiteSpace($skill.speedUpNameKey) -or [string]::IsNullOrWhiteSpace($skill.speedUpDescriptionKey) -or

                    $skill.speedUpNameKey -cnotin $messages.key -or $skill.speedUpDescriptionKey -cnotin $messages.key) {

                    throw "Battle speed-up variant references or coefficients are invalid for $key."

                }

            } elseif ($skill.speedUpIconAsset -or $skill.speedUpNameKey -or $skill.speedUpDescriptionKey -or

                $null -ne $skill.speedUpAttackRateBp -or $null -ne $skill.speedUpPowerBp) {

                throw "Battle speed-up variant requires a presentation for $key."

            }

            if ($skill.burnPresentationId -and ($skill.soulBurnCost -le 0 -or

                $skill.burnPresentationId -ceq $skill.presentationId -or $skill.burnPresentationId -cnotin $imported[0].skills.id)) {

                throw "Battle Soul Burn presentation is invalid for $key."

            }

            if ($skill.counterPresentationId -and ($skill.target -cne 'passive' -or

                $skill.counterPresentationId -ceq $skill.presentationId -or $skill.counterPresentationId -cnotin $imported[0].skills.id)) {

                throw "Invalid counterattack graph for $key."

            }

        }
    }
}

function Export-BattleCatalog {
    param([string]$Repo, [string]$JsonDir, $CharacterCatalog, [object[]]$CharacterMessages)
    $runtime = New-BattleCatalogData -Repo $Repo -JsonDir $JsonDir -CharacterMessages $CharacterMessages
    Confirm-BattleImportedArt -Repo $Repo -Runtime $runtime -CharacterCatalog $CharacterCatalog
    Write-BattleCatalogData -Runtime $runtime -Path (Join-Path $JsonDir 'battle-catalog.json')
}

function Write-BattleCatalogData {
    param($Runtime, [string]$Path)
    $canonicalJson = ($runtime | ConvertTo-Json -Depth 20).Replace(([string][char]13 + [char]10), [string][char]10)

    [IO.File]::WriteAllText((Resolve-NamePath -Path $Path -Write), $canonicalJson + [char]10,

        [Text.UTF8Encoding]::new($false))

}
