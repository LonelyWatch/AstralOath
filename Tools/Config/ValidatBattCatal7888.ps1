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
        if ($skill.hidden -and ($skill.slot -ne 4 -or $skill.target -cne 'one_enemy' -or
            $skill.cooldownTurns -ne 0 -or $skill.soulBurnCost -ne 0 -or
            @($Enhancements | Where-Object skillId -CEQ $skill.id).Count -gt 0)) {
            throw "Hidden follow-up must be an unselectable fourth skill without cooldown, burn or enhancement: $($skill.id)."
        }
    }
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

function Confirm-BattleExtendedEffect {
    param($Effect)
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
                $Effect.status -ceq 'none' -and $Effect.turns -eq 0 -and $Effect.value -eq 1 -and $Effect.condition -ceq 'none'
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
    if (-not $valid -or $Effect.recipient -cne 'self' -or -not $validChance -or $Effect.condition -cne 'none') {
        throw "Invalid critical reflection, guard growth or evasion effect: $($Effect.id)."
    }
}

function Export-BattleCatalog {
    param([string]$Repo, [string]$JsonDir, $CharacterCatalog, [object[]]$CharacterMessages)

    $heroes = @(Get-Content -LiteralPath (Resolve-NamePath -Path (Join-Path $JsonDir 'battle_battleheroes.json')) -Raw -Encoding UTF8 | ConvertFrom-Json)
    $growthPresets = @(Get-Content -LiteralPath (Resolve-NamePath -Path (Join-Path $JsonDir 'battle_battlegrowthpresets.json')) -Raw -Encoding UTF8 | ConvertFrom-Json)
    $awakeningSteps = @(Get-Content -LiteralPath (Resolve-NamePath -Path (Join-Path $JsonDir 'battle_battleawakeningsteps.json')) -Raw -Encoding UTF8 | ConvertFrom-Json)
    $skills = @(Get-Content -LiteralPath (Resolve-NamePath -Path (Join-Path $JsonDir 'battle_battleskills.json')) -Raw -Encoding UTF8 | ConvertFrom-Json)
    $effects = @(Get-Content -LiteralPath (Resolve-NamePath -Path (Join-Path $JsonDir 'battle_battleskilleffects.json')) -Raw -Encoding UTF8 | ConvertFrom-Json)
    $enhancements = @(Get-Content -LiteralPath (Resolve-NamePath -Path (Join-Path $JsonDir 'battle_battleskillenhancements.json')) -Raw -Encoding UTF8 | ConvertFrom-Json)
    $messages = @(Get-Content -LiteralPath (Resolve-NamePath -Path (Join-Path $JsonDir 'battle_battlemessages.json')) -Raw -Encoding UTF8 | ConvertFrom-Json)

    $skillSource = Get-Content -LiteralPath (Resolve-NamePath -Path (Join-Path $Repo 'Config/BattleText/original-zhs.json')) -Raw -Encoding UTF8 | ConvertFrom-Json
    # The pinned Luban turns blank nullable numeric CSV cells into zero. Keep source presence separate from a legitimate explicit zero.
    $sourceSkillRows = @(([IO.File]::ReadAllText((Resolve-NamePath -Path (Join-Path $Repo 'Config/Tables/battle_skills.csv'))) -replace '\A##,', 'note,') | ConvertFrom-Csv)

    if ($heroes.Count -eq 0) { throw 'Battle catalog requires at least one hero.' }
    foreach ($message in $messages) {
        if ($message.key -cnotmatch '\Abattle\.[a-z][a-z0-9_]*(?:\.[a-z][a-z0-9_]*)+\z' -or
            [string]::IsNullOrWhiteSpace($message.zhCn)) {
            throw "Battle localization is invalid: $($message.key)."
        }
    }

    $beneficialStatuses = @('AttackUp','DefenseUp','Immunity','Barrier','Counter','SpeedUp','EvasionUp','CriticalResistanceUp','Stealth','Indomitable',
        'GreaterSpeedUp','CriticalDamageUp','EffectivenessUp','Invincible','CriticalChanceUp','ContinuousHealing',
        'Immortality','GreaterAttackUp','DamageLimit','SpiritlordProtection','Rage','Reflect','SkillNullifier','Vigor','Perception','MagicBarrier','Idol','PenetrationResistanceUp','SpiritBlessing','WeaknessExploit','Phantom','Escort')
    $harmfulStatuses = @('Stun','SpeedDown','AttackDown','DefenseDown','Unhealable','Silence','Provoke','Poison','Burn','Bleed',
        'HitChanceDown','Unbuffable','Targeted','Bomb','VampiricTouch','MagicNail','Sleep','Restrict','Bind','Venom','Frostbite','Rupture')
    $validStatuses = @('none','CriticalCharge','DeathGrowth','DefenseGrowth','GuardHitCount','AttackMomentum','SpeedMomentum') + $beneficialStatuses + $harmfulStatuses

    $heroClasses = @('knight','warrior','thief','ranger','mage','soul_weaver')
    $zodiacs = @('aries','taurus','gemini','cancer','leo','virgo','libra','scorpio','sagittarius','capricorn','aquarius','pisces')
    foreach ($preset in $growthPresets) {
        if ($preset.id -cnotmatch '\A[a-z][a-z0-9_]*\z' -or
            $preset.heroClass -cnotin $heroClasses -or $preset.zodiac -cnotin $zodiacs) {
            throw "Battle growth preset is invalid: $($preset.id)."
        }
    }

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
        $ranks = @($awakeningSteps | Where-Object heroId -CEQ $id | Select-Object -ExpandProperty rank | Sort-Object)
        if (($ranks -join ',') -cne '1,2,3,4,5,6') {
            throw "Battle awakening rank set must be 1 through 6 exactly once for $id."
        }
        $imported = @($CharacterCatalog.characters | Where-Object id -CEQ $id)
        if ($imported.Count -ne 1 -or $imported[0].displayNameKey -cne $hero.nameKey) {
            throw "Battle hero must match an imported character and its name key: $id."
        }
        $ownedSkills = @($skills | Where-Object heroId -CEQ $id)
        Confirm-BattleSkillVisibility -HeroId $id -Skills $ownedSkills -Enhancements $enhancements
        foreach ($skill in $ownedSkills) {
            $slot = [int]$skill.slot
            $key = "$id.s$slot"
            if ($skill.id -cne $key) { throw "Battle skill slot ID must be $key." }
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
                if ($skill.hidden -and $namedGraph.Count -ne 1) { throw "Missing original hidden follow-up graph for $key." }
                if (-not $skill.hidden -and -not $missingPassiveGraph -and ($namedGraph.Count -ne 1 -or $graphSlot -lt 0 -or
                    $graphSlot -ge @($imported[0].skills).Count -or $imported[0].skills[$graphSlot].id -cne $skill.presentationId)) {
                    throw "Battle skill presentation does not match the imported graph for $key."
                }
            }
            $iconDir = 'Assets/Game/Modules/BattleScene/Res/Textures/Hud/Skills'
            $sourceIcon = [string]$skillSource.entries.PSObject.Properties[$skill.nameKey].Value.sourceIcon
            if ($sourceIcon -cnotmatch '\A[a-z0-9_]+\z' -or $skill.iconAsset -cne "$iconDir/$sourceIcon.png" -or
                -not (Test-Path -LiteralPath (Resolve-NamePath -Path (Join-Path $Repo $skill.iconAsset)) -PathType Leaf)) {
                throw "Battle skill icon does not match the imported asset for $key."
            }
            if ($skill.alternatePresentationStatus -or $skill.alternatePresentationId) {
                if ($skill.alternatePresentationStatus -cnotin ($beneficialStatuses + $harmfulStatuses + @('RandomMiddleRoll')) -or $skill.target -ceq 'passive' -or
                    $skill.alternatePresentationId -ceq $skill.presentationId -or
                    $skill.alternatePresentationId -cnotin $imported[0].skills.id) {
                    throw "Invalid status-dependent skill presentation for $key."
                }
            }
            if ($skill.alternateNameKey -or $skill.alternateDescriptionKey -or $skill.alternateIconAsset) {
                if ($skill.alternatePresentationStatus -cnotin $beneficialStatuses -or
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
            if ($skill.burnPresentationId -and ($skill.soulBurnCost -le 0 -or
                $skill.burnPresentationId -ceq $skill.presentationId -or $skill.burnPresentationId -cnotin $imported[0].skills.id)) {
                throw "Battle Soul Burn presentation is invalid for $key."
            }
            if ($skill.counterPresentationId -and ($skill.target -cne 'passive' -or
                $skill.counterPresentationId -ceq $skill.presentationId -or $skill.counterPresentationId -cnotin $imported[0].skills.id)) {
                throw "Invalid counterattack graph for $key."
            }
            $burn = $skill.soulBurnKind
            $turns = $skill.soulBurnTurns
            if ($burn -cnotin @('none','reduce_cooldown','increase_damage','increase_damage_no_dual','enhance_effect','increase_healing','increase_healing_no_dual','extend_granted_buffs','extra_turn','refill_resource','ignore_resistance','maximum_hits','team_heal','increase_barrier','all_enemies') -or
                (($skill.soulBurnCost -eq 0) -ne ($burn -ceq 'none')) -or
                (($turns -gt 0) -ne ($burn -cin @('reduce_cooldown','extend_granted_buffs'))) -or
                ($burn -ceq 'refill_resource' -and ($skill.resourceCost -le 0 -or $hero.resourceMaximum -eq 0)) -or
                ($burn -ceq 'reduce_cooldown' -and $turns -gt $skill.cooldownTurns) -or
                ($null -ne $skill.burnAttackRateBp -and $burn -cnotin @('increase_damage','increase_damage_no_dual')) -or
                ($burn -ceq 'increase_damage_no_dual' -and ($null -eq $skill.burnAttackRateBp -or $skill.slot -ne 1))) {
                throw "Battle skill soul burn is invalid for $key."
            }
            $hasDamageEffect = @($effects | Where-Object { $_.skillId -ceq $key -and $_.operation -ceq 'damage' }).Count -gt 0
            $coefficientSource = @($sourceSkillRows | Where-Object id -CEQ $key)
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
                if ($null -ne $coefficient -and (($coefficient -lt 1 -and -not ($property -ceq 'attackRateBp' -and $coefficient -eq 0 -and ($skill.casterHealthDamageBp -gt 0 -or $skill.casterDefenseDamageBp -gt 0))) -or $coefficient -gt $limit)) {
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

    Confirm-BattleOriginalText -Repo $Repo -Messages $messages -Skills $skills -Statuses ($beneficialStatuses + $harmfulStatuses)
    foreach ($skill in $skills) {
        $program = @($effects | Where-Object skillId -CEQ $skill.id | Sort-Object order)
        $passive = $skill.target -ceq 'passive'
        $triggersAttack = @($program | Where-Object phase -CEQ 'after_ally_attack').Count -gt 0
        $guardsAlly = @($program | Where-Object phase -CEQ 'after_ally_damaged').Count -gt 0
        if ($program.Count -eq 0 -or ($passive -and
            ($skill.soulGain -ne 0 -or $skill.soulBurnCost -ne 0 -or ($skill.cooldownTurns -gt 0 -and -not $triggersAttack -and -not $guardsAlly -and -not @($program | Where-Object phase -CEQ 'after_enemy_skill').Count -and -not @($program | Where-Object phase -CEQ 'on_lethal_damage').Count -and -not @($program | Where-Object phase -CEQ 'on_defeated').Count -and -not @($program | Where-Object operation -CEQ 'cleanse_defense_proc').Count -and -not @($program | Where-Object operation -CEQ 'attacked_status_proc').Count -and -not @($program | Where-Object phase -CEQ 'on_attacked_ready').Count)))) {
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
            turn_start = @('cleanse','apply_status','reset_cooldown','heal_target_health','cleanse_debuffed_ally_group')
            passive = @('passive_evasion','ally_evasion','missing_health_stats','enemy_evasion_reduction','passive_critical_chance','passive_critical_chance_fixed','passive_critical_resistance','passive_attack','passive_defense','reflect_on_critical','passive_attack_fixed','passive_critical_resistance_fixed','passive_effect_resistance_fixed','passive_dual_chance','healing_received_reduction')
            after_enemy_skill = @('trigger','cleanse','apply_status','reset_cooldown')
            after_enemy_non_attack = @('readiness')
            on_attacked_ready = @('apply_status')
            impact = @('damage_bonus')
            on_attacked = @('cleanse_defense_proc','cleanse','readiness','readiness_bonus','counterattack','cleanse_once_on_critical','cooldown_on_attacked','cooldown_on_critical','readiness_on_evasion','defense_on_attacked','defense_every_hits','attacked_status_proc','apply_status')
            damage_guard = @('damage_reduction','attack_damage_limit','immobilize_immunity')
            after_ally_attack = @('trigger','damage','apply_status','readiness','target_missing_health_damage_bonus')
            after_ally_damaged = @('trigger','awakened_cooldown_reduction','target_health_barrier','apply_status','cleanse','cleanse_all','readiness','readiness_single_ally','readiness_other_ally_attacked')
            counter_basic = @('damage','apply_status','reduce_readiness','grant_soul')
            after_caster_attack = @('readiness','stack_attack_momentum','stack_speed_momentum')
            after_caster_critical = @('apply_status','random_buff','random_buff_option','readiness')
            after_caster_kill = @('trigger','apply_status','damage','grant_soul')
            on_lethal_damage = @('life_floor','life_floor_once','apply_status','reset_cooldown','heal_target_health')
            on_defeated = @('self_revive','resource_gain','readiness_fixed')
            battle_start = @('apply_status','opening_attack_from_health')
            turn_end = @('apply_status')
            after_ally_critical = @('critical_charge','readiness_fixed')
            on_critical_attacked = @('critical_counter_trigger')
            critical_counter = @('damage','caster_missing_health_damage_bonus','grant_soul')
            after_unit_defeated = @('death_growth','reduce_cooldown_ally_death')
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
            'balance_health','heal_caster_attack','hit_chance_bonus','burn_power_override','second_target_if_third_cooling','remove_status','reduce_debuff_durations','awakened_cooldown_reduction')
        $lastPhase = 0
        $hasDamage = $false
        for ($index = 0; $index -lt $program.Count; $index++) {
            $effect = $program[$index]
            $order = $index + 1
            $phase = [array]::IndexOf($activeStages, $effect.phase)
            $operation = $effect.operation
            Confirm-BattleExtendedEffect -Effect $effect
            $usesStatus = $operation -cin @('apply_status','repeat_if_status','random_buff_option','detonate','readiness_per_status_applied','random_status_option','damage_bonus_per_status','readiness_per_target_status','aoe_if_status','remove_status','defense_every_hits','attacked_status_proc','stack_attack_momentum','stack_speed_momentum')
            $isModifier = $operation -cin @('damage_bonus','damage_bonus_per_debuff','critical_damage_bonus','defense_penetration','attack_rate_bonus','defense_rate_bonus','health_rate_bonus','burn_health_rate_bonus','burn_healing_rate_bonus','elemental_advantage')
            $usesResourceThreshold = $isModifier -and $effect.condition -ceq 'caster_has_resource'
            if (($operation -ceq 'guaranteed_critical' -and ($skill.alwaysCritical -or $effect.phase -cne 'impact' -or
                    $effect.recipient -cne 'self' -or $effect.value -ne 1 -or $effect.chanceBp -ne 10000 -or
                    $effect.condition -cne 'caster_skill_awakened')) -or
                ($operation -cin @('readiness_per_critical','readiness_per_target','readiness_per_status_applied') -and
                    ($effect.phase -cne 'after_attack' -or $effect.recipient -cne 'self' -or
                    $effect.chanceBp -ne 10000 -or $effect.value -lt 1 -or $effect.value -gt 10000)) -or
                ($operation -ceq 'reduce_resource' -and ($effect.phase -cne 'before_attack' -or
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
                ($effect.phase -ceq 'battle_start' -or $phase -ge $lastPhase) -and $operation -cin $activeOperations -and (-not $isModifier -or $effect.phase -ceq 'impact')
            }
            if ($effect.order -ne $order -or $effect.id -cne "$($skill.id).$order" -or -not $validPhase -or
                $effect.recipient -cnotin @('targets','self','allies','other_allies','target_and_lowest_ally','highest_attack_other_ally','two_debuffed_allies','lowest_health_ally','dead_allies','caster_and_targets','highest_attack_ally','enemies','attacker') -or
                ($usesStatus -ne ($effect.status -cne 'none')) -or
                $effect.status -cnotin $validStatuses -or
                $effect.condition -cnotin @('none','recipient_health_above_half','recipient_is_hero','recipient_lower_attack','recipient_above_thirty_percent','recipient_low_thirty_awakened','recipient_low_thirty_unawakened','recipient_fire','caster_health_below_half','caster_health_at_least_half',
                    'caster_health_above_half','caster_health_at_most_half','unawakened_above_half_health','awakened_or_at_most_half_health','caster_has_resource','caster_buffed','recipient_buffed','recipient_debuffed_after_skill_awakening','recipient_health_at_most_half','single_target_attack',
                    'target_hit_critical','attack_critical','attack_critical_after_skill_awakening','attack_critical_unawakened','caster_indomitable',
                    'ally_suffered_critical','back_row_immobilized','other_ally_attacked_below_thirty_percent',
                    'caster_not_indomitable','caster_skill_awakened','caster_skill_not_awakened','target_readiness_drained','caster_health_below_three_quarters',
                    'caster_speed_buffed','caster_speed_buffed_after_skill_awakening','defeated_target','enemy_debuffed','resource_full','resource_not_full','resource_full_after_awakening',
                    'caster_buffed_non_dual','caster_buffed_non_dual_burn','caster_at_least_three_buffs','caster_fewer_than_three_buffs',
                    'recipient_bleeding','caster_enraged','recipient_magic_nail','caster_has_vigor','recipient_bound','self_attacked_at_half','self_attacked_debuffed','enemy_has_frostbite','recipient_not_elite_or_boss','awakened_recipient_debuffed','ally_poisoned','awakened_kill','unawakened_kill','caster_idol','caster_not_idol','caster_invincible','caster_invincible_awakened','soul_burn','no_soul_burn','basic_or_ultimate_kill','recipient_started_alive','recipient_started_dead','caster_stealthed','caster_debuff_free','recipient_at_most_thirty_percent','attack_hit','dual_attack','not_dual_attack','dual_attack_awakened','caster_not_speed_buffed','battle_pvp','all_target_attack','other_ally_defeated','recipient_started_below_half','recipient_started_debuffed','other_ally_attacked') -or
                $effect.chanceBonusStatus -cnotin @('none','AttackDown') -or
                (($effect.chanceBonusStatus -ceq 'none') -ne ($effect.chanceBonusBp -eq 0)) -or
                ($operation -cin @('cleanse','dispel','reduce_readiness','reduce_readiness_double','transfer_debuff','extend_cooldown') -and $effect.value -le 0) -or
                ($operation -cin @('extend_cooldown','transfer_debuff') -and $effect.value -gt 4) -or
                ($operation -cin @('reduce_readiness_double','transfer_debuff') -and
                    ($effect.phase -cne 'after_hit' -or $effect.recipient -cne 'targets')) -or
                ($effect.condition -ceq 'target_readiness_drained' -and
                    ($effect.phase -cne 'after_hit' -or $effect.recipient -cne 'targets')) -or
                (($effect.turns -gt 0) -ne ($operation -cin @('apply_status','target_health_barrier','random_buff_option','random_status_option','weighted_attack','caster_health_barrier','readiness_per_target_status','stack_attack','caster_attack_barrier','trigger_readiness','repeat_on_kill','level_barrier','critical_charge','death_growth','defense_on_attacked','defense_every_hits','attacked_status_proc','stack_attack_momentum','stack_speed_momentum') -or $usesResourceThreshold)) -or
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
                        -not ($operation -cin @('critical_damage_bonus','damage_bonus_per_debuff','burn_healing_rate_bonus') -and $effect.condition -ceq 'none') -and
                        -not ($operation -ceq 'damage_bonus_per_debuff' -and $effect.condition -ceq 'caster_skill_awakened') -and
                        -not ($operation -ceq 'elemental_advantage' -and $effect.condition -cin @('none','caster_speed_buffed_after_skill_awakening','caster_skill_awakened')) -and
                        -not ($operation -ceq 'defense_penetration' -and $effect.condition -cin @('no_soul_burn','caster_invincible','caster_invincible_awakened')) -and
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
                ($lifecycle -and (($effect.chanceBp -ne 10000 -and -not ($effect.phase -ceq 'turn_end' -and $operation -ceq 'apply_status' -and $effect.condition -ceq 'caster_debuff_free')) -or ($operation -ceq 'apply_status' -and $effect.status -cnotin $beneficialStatuses) -or
                    $effect.chanceBonusBp -ne 0)) -or
                (($lifecycle -or $effect.phase -ceq 'on_attacked') -and $effect.recipient -cne 'self' -and
                    -not ($effect.phase -ceq 'on_attacked' -and (($operation -ceq 'readiness' -and $effect.recipient -ceq 'allies') -or ($operation -ceq 'apply_status' -and $effect.recipient -ceq 'attacker')))) -or
                ($triggersAttack -and $operation -ceq 'damage' -and $effect.recipient -cne 'targets')) {
                throw "Battle triggered effect arguments are invalid for $($effect.id)."
            }
            $newArgumentError = switch ($operation) {
                'balance_health' { $effect.phase -cne 'impact' -or $effect.recipient -cne 'targets' -or $skill.target -cne 'one_ally' -or $effect.value -ne 0 -or $effect.condition -cne 'none' -or $effect.chanceBp -ne 10000 }
                'heal_caster_attack' { -not (($effect.phase -ceq 'after_attack' -and $effect.recipient -ceq 'allies') -or ($effect.phase -ceq 'impact' -and ($effect.recipient -ceq 'targets' -or ($effect.recipient -ceq 'allies' -and $skill.target -ceq 'all_allies')))) -or $effect.value -lt 1 -or $effect.value -gt 10000 -or $effect.chanceBp -ne 10000 }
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
                ($effect.condition -ceq 'battle_pvp' -and $operation -cne 'injury') -or
                ($effect.condition -ceq 'attack_hit' -and ($effect.phase -cne 'after_caster_attack' -or $operation -cne 'readiness')) -or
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
            if ($effect.phase -cne 'battle_start') { $lastPhase = $phase }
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
        $steps = @($enhancements | Where-Object skillId -CEQ $skill.id | Sort-Object step)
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
            $step = $index + 1
            if ($row.step -ne $step -or $row.id -cne "$($skill.id).e$step" -or
                $row.kind -cnotin @('damage_bp','healing_bp','effect_chance_bp','cooldown_turns','readiness_bp','soul_gain','counter_chance_bp','barrier_bp','barrier_multiplier_bp','damage_limit_reduction_bp','resource_cost','resource_gain','passive_stat_bp','healing_and_readiness_bp')) {
                throw "Battle skill enhancement sequence is invalid for $($skill.id)."
            }
            if (($row.kind -ceq 'resource_gain' -and ($skill.resourceGain -le 0 -or $row.value -le 0)) -or
                ($row.kind -ceq 'counter_chance_bp' -and -not @($program | Where-Object operation -CEQ 'counterattack').Count) -or
                ($row.kind -ceq 'damage_limit_reduction_bp' -and -not @($program | Where-Object operation -CEQ 'attack_damage_limit').Count) -or
                ($row.kind -cin @('barrier_bp','barrier_multiplier_bp') -and -not @($program | Where-Object { $_.status -ceq 'Barrier' -or $_.operation -cin @('target_health_barrier','caster_health_barrier','caster_attack_barrier') }).Count)) {
                throw "Battle enhancement has no matching effect for $($row.id)."
            }
            if ($row.kind -ceq 'resource_cost') {
                $resourceCost -= $row.value
                if ($row.value -le 0 -or $resourceCost -lt 0) { throw "Battle skill enhancement has invalid resource cost for $($skill.id)." }
            }
            if ($row.kind -ceq 'cooldown_turns') {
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
        skills = $skills
        effects = $effects
        enhancements = $enhancements
        messages = @($messages) + @($heroNames)
    }
    $canonicalJson = ($runtime | ConvertTo-Json -Depth 20).Replace(([string][char]13 + [char]10), [string][char]10)
    [IO.File]::WriteAllText((Resolve-NamePath -Path (Join-Path $JsonDir 'battle-catalog.json') -Write), $canonicalJson + [char]10,
        [Text.UTF8Encoding]::new($false))
}
