#requires -Version 7.0
[CmdletBinding()]
param([string]$Repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..')),
      [string]$JsonDir,
      [string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
$Repo = [IO.Path]::GetFullPath($Repo)
if (-not $JsonDir) { $JsonDir = Join-Path $Repo '.artifacts/config/json' }
if (-not $OutputDirectory) { $OutputDirectory = Join-Path $Repo '.artifacts/battle-catalog-bounds' }
$JsonDir = [IO.Path]::GetFullPath($JsonDir)
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
. (Join-Path $Repo 'Tools/Config/ValidatBattCatal7888.ps1')
# Export indexes must preserve every row, including duplicates and case distinctions.
$indexRows = @(
    [pscustomobject]@{ skillId = 'c1001.s1'; order = 2 }
    [pscustomobject]@{ skillId = 'C1001.s1'; order = 3 }
    [pscustomobject]@{ skillId = 'c1001.s1'; order = 1 }
)
$index = New-BattleRowIndex -Rows $indexRows -Field skillId
if ($index.Count -ne 2 -or ($index['c1001.s1'].order -join ',') -cne '2,1' -or
    $index["c10`u{ad}01.s1"].Count -ne 2 -or
    $index['C1001.s1'].Count -ne 1 -or $index.ContainsKey('missing') -or
    -not [object]::ReferenceEquals($indexRows[0], $index['c1001.s1'][0]) -or
    (New-BattleRowIndex -Rows @() -Field skillId).Count -ne 0) {
    throw 'Export row indexing lost case, multiplicity, order or isolation between calls.'
}

$inputs = @('battle_battleheroes.json','battle_battlegrowthpresets.json','battle_battleawakeningsteps.json',
    'battle_battlespecialties.json','battle_battleskills.json','battle_battleskilleffects.json',
    'battle_battleskillenhancements.json','battle_battlemessages.json')
$catalogPath = Resolve-NamePath -Path (Join-Path $JsonDir 'characterlab-catalog-runtime.json')
$messagesPath = Resolve-NamePath -Path (Join-Path $JsonDir 'characterlab_messages.json')
$catalog = Get-Content -LiteralPath $catalogPath -Raw -Encoding UTF8 | ConvertFrom-Json
$labMessages = @(Get-Content -LiteralPath $messagesPath -Raw -Encoding UTF8 | ConvertFrom-Json)
$heroInput = @(Get-Content -LiteralPath (Resolve-NamePath -Path (Join-Path $JsonDir 'battle_battleheroes.json')) -Raw -Encoding UTF8 | ConvertFrom-Json)
if ($heroInput.Count -lt 100 -or @($catalog.characters).Count -ne $heroInput.Count) {
    throw 'BattleCatalogBounds requires the actual generated 100-or-later roster and matching imported character catalog.'
}
$skillInput = @(Get-Content -LiteralPath (Resolve-NamePath -Path (Join-Path $JsonDir 'battle_battleskills.json')) -Raw -Encoding UTF8 | ConvertFrom-Json)
foreach ($hero in @('c3012','c3015')) {
    $extra = @($skillInput | Where-Object { $_.heroId -ceq $hero -and $_.slot -eq 4 })
    if ($extra.Count -ne 1 -or -not $extra[0].hidden) { throw "Actual hidden follow-up fixture is missing: $hero.s4" }
}
function Read-Case([string]$name) {
    @(Get-Content -LiteralPath (Join-Path $caseDirectory $name) -Raw -Encoding UTF8 | ConvertFrom-Json)
}
function Write-Case([string]$name, [object[]]$rows) {
    [IO.File]::WriteAllText((Join-Path $caseDirectory $name), (ConvertTo-Json -InputObject @($rows) -Depth 80) + [char]10,
        [Text.UTF8Encoding]::new($false))
}
function Skill-Case([string]$id) {
    $rows = @(Read-Case 'battle_battleskills.json')
    $found = @($rows | Where-Object id -CEQ $id)
    if ($found.Count -ne 1) { throw "Mutation setup: skill not unique: $id" }
    return $found[0]
}
function Effect-Case([string]$id) {
    $rows = @(Read-Case 'battle_battleskilleffects.json')
    $found = @($rows | Where-Object id -CEQ $id)
    if ($found.Count -ne 1) { throw "Mutation setup: effect not unique: $id" }
    return $found[0]
}
function Change-Skill([string]$id, [string]$field, $value) {
    $rows = @(Read-Case 'battle_battleskills.json')
    $found = @($rows | Where-Object id -CEQ $id)
    if ($found.Count -ne 1) { throw "Mutation setup: skill not unique: $id" }
    $found[0].$field = $value
    Write-Case 'battle_battleskills.json' $rows
}
function Change-Effect([string]$id, [string]$field, $value) {
    $rows = @(Read-Case 'battle_battleskilleffects.json')
    $found = @($rows | Where-Object id -CEQ $id)
    if ($found.Count -ne 1) { throw "Mutation setup: effect not unique: $id" }
    $found[0].$field = $value
    Write-Case 'battle_battleskilleffects.json' $rows
}
function Remove-Effect([string]$id) {
    $rows=@(Read-Case 'battle_battleskilleffects.json')
    $removed=@($rows|Where-Object id -CEQ $id)
    if($removed.Count-ne1){throw "Mutation setup: effect not unique: $id"}
    $skill=$removed[0].skillId
    $rows=@($rows|Where-Object id -CNE $id)
    $owned=@($rows|Where-Object skillId -CEQ $skill|Sort-Object order)
    for($i=0;$i-lt$owned.Count;$i++){$owned[$i].order=$i+1;$owned[$i].id=$skill+'.'+($i+1)}
    Write-Case 'battle_battleskilleffects.json' $rows
}
function Swap-EffectOrder([string]$first,[string]$second) {
    $rows=@(Read-Case 'battle_battleskilleffects.json')
    $a=@($rows|Where-Object id -CEQ $first);$b=@($rows|Where-Object id -CEQ $second)
    if($a.Count-ne1-or$b.Count-ne1-or$a[0].skillId-cne$b[0].skillId){throw 'Mutation setup: pair not unique within one skill'}
    $order=$a[0].order;$a[0].order=$b[0].order;$b[0].order=$order
    $a[0].id=$a[0].skillId+'.'+$a[0].order;$b[0].id=$b[0].skillId+'.'+$b[0].order
    Write-Case 'battle_battleskilleffects.json' $rows
}
function Change-Enhancement([string]$id,[string]$field,$value) {
    $rows=@(Read-Case 'battle_battleskillenhancements.json')
    $found=@($rows|Where-Object id -CEQ $id)
    if($found.Count-ne1){throw "Mutation setup: enhancement not unique: $id"}
    $found[0].$field=$value
    Write-Case 'battle_battleskillenhancements.json' $rows
}
$cases = @(
    @{name='baseline100'; mutate={}; rejection=$null},
    @{name='hidden_public'; mutate={Change-Skill 'c3012.s4' 'hidden' $false}; rejection='^Public battle skill slots must be S1/S2/S3 exactly once for c3012\.$'},
    @{name='hidden_cooldown'; mutate={Change-Skill 'c3012.s4' 'cooldownTurns' 1}; rejection='^Hidden follow-up must be an unselectable fourth skill without cooldown, burn or enhancement: c3012\.s4\.$'},
    @{name='hidden_burn'; mutate={Change-Skill 'c3012.s4' 'soulBurnCost' 10}; rejection='^Hidden follow-up must be an unselectable fourth skill without cooldown, burn or enhancement: c3012\.s4\.$'},
    @{name='hidden_enhancement'; mutate={
        $rows=@(Read-Case 'battle_battleskillenhancements.json')
        $rows += [pscustomobject]@{id='c3012.s4.e1';skillId='c3012.s4';step=1;kind='damage_bp';value=500}
        Write-Case 'battle_battleskillenhancements.json' $rows
    }; rejection='^Hidden follow-up must be an unselectable fourth skill without cooldown, burn or enhancement: c3012\.s4\.$'},
    @{name='hidden_missing_graph'; mutate={Change-Skill 'c3012.s4' 'presentationId' 'c_missing_source_graph'}; rejection='^Missing original hidden follow-up graph for c3012\.s4\.$'},
    @{name='public_missing_enhancements'; mutate={
        $rows=@(Read-Case 'battle_battleskillenhancements.json' | Where-Object skillId -CNE 'c3012.s1')
        Write-Case 'battle_battleskillenhancements.json' $rows
    }; rejection='^Battle skill enhancement steps missing for c3012\.s1\.$'},
    @{name='direct_wrong_recipient'; mutate={Change-Effect 'c3004.s2.1' 'recipient' 'enemies'}; rejection='^Invalid critical reflection, guard growth or evasion effect: c3004\.s2\.1\.$'},
    @{name='direct_wrong_chance'; mutate={Change-Effect 'c3004.s2.1' 'chanceBp' 5000}; rejection='^Invalid critical reflection, guard growth or evasion effect: c3004\.s2\.1\.$'},
    @{name='direct_mixed_legacy'; mutate={
        $rows=@(Read-Case 'battle_battleskilleffects.json')
        $rows += [pscustomobject]@{id='c3004.s2.4';skillId='c3004.s2';order=4;phase='after_ally_damaged';operation='readiness';recipient='self';status='none';chanceBp=10000;turns=0;value=1000;condition='none';chanceBonusStatus='none';chanceBonusBp=0}
        Write-Case 'battle_battleskilleffects.json' $rows
    }; rejection='^Direct ally-readiness cannot mix legacy guard effects for c3004\.s2\.$'},
    @{name='legacy_missing_trigger'; mutate={
        $rows=@(Read-Case 'battle_battleskilleffects.json' | Where-Object { -not ($_.skillId -ceq 'c1036.s2' -and $_.operation -ceq 'trigger') })
        $owned=@($rows | Where-Object skillId -CEQ 'c1036.s2' | Sort-Object order)
        if($owned.Count-ne3){throw 'Mutation setup: expected three remaining native c1036 guard effects'}
        for($i=0;$i-lt$owned.Count;$i++){$owned[$i].order=$i+1;$owned[$i].id='c1036.s2.'+($i+1)}
        Write-Case 'battle_battleskilleffects.json' $rows
    }; rejection='^Ally protection requires exactly one activation condition for c1036\.s2\.$'},
    @{name='defense_bad_stack_turns'; mutate={Change-Effect 'c3005.s2.1' 'turns' 4}; rejection='^Invalid critical reflection, guard growth or evasion effect: c3005\.s2\.1\.$'},
    @{name='defense_wrong_status'; mutate={Change-Effect 'c3005.s2.2' 'status' 'AttackUp'}; rejection='^Invalid critical reflection, guard growth or evasion effect: c3005\.s2\.2\.$'},
    @{name='old_readiness_positive_turns'; mutate={Change-Effect 'c3013.s3.1' 'turns' 1}; rejection='^Battle skill effect sequence or arguments are invalid for c3013\.s3\.1\.$'},
    @{name='judith_zero_cooldown'; mutate={Change-Skill 'c3011.s2' 'cooldownTurns' 0}; rejection='^Attacked status proc requires its one-turn passive cooldown for c3011\.s2\.$'},
    @{name='judith_two_cooldown'; mutate={Change-Skill 'c3011.s2' 'cooldownTurns' 2}; rejection='^Attacked status proc requires its one-turn passive cooldown for c3011\.s2\.$'},
    @{name='turn_start_team_heal'; mutate={Change-Effect 'c3003.s2.1' 'recipient' 'allies'}; rejection='^Invalid critical reflection, guard growth or evasion effect: c3003\.s2\.1\.$'},
    @{name='evasion_wrong_cooldown'; mutate={Change-Effect 'c3014.s2.2' 'value' 2}; rejection='^Invalid critical reflection, guard growth or evasion effect: c3014\.s2\.2\.$'}
)
if (@($heroInput | Where-Object id -CEQ 'c3021').Count -eq 1) {
    $cases += @(
        @{name='awakened_rate_wrong_phase';mutate={Change-Effect 'c3021.s3.4' 'phase' 'after_hit'};rejection='^Battle skill effect sequence or arguments are invalid for c3021\.s3\.4\.$'},
        @{name='awakened_rate_wrong_recipient';mutate={Change-Effect 'c3021.s3.4' 'recipient' 'targets'};rejection='^Battle triggered effect arguments are invalid for c3021\.s3\.4\.$'},
        @{name='awakened_rate_bad_value';mutate={Change-Effect 'c3021.s3.4' 'value' 10001};rejection='^Battle triggered effect arguments are invalid for c3021\.s3\.4\.$'},
        @{name='injury_after_attack_without_mode';mutate={Change-Effect 'c3025.s1.2' 'condition' 'none'};rejection='^Battle triggered effect arguments are invalid for c3025\.s1\.2\.$'},
        @{name='pvp_condition_wrong_operation';mutate={Change-Effect 'c3025.s1.2' 'operation' 'readiness'};rejection='^Battle attack-origin or mode condition is invalid for c3025\.s1\.2\.$'},
        @{name='fixed_passive_wrong_chance';mutate={Change-Effect 'c3024.s2.1' 'chanceBp' 5000};rejection='^Invalid fixed passive, attack completion or debuff duration effect: c3024\.s2\.1\.$'},
        @{name='debuff_shortening_wrong_recipient';mutate={Change-Effect 'c3034.s3.1' 'recipient' 'targets'};rejection='^Invalid fixed passive, attack completion or debuff duration effect: c3034\.s3\.1\.$'},
        @{name='momentum_wrong_hidden_status';mutate={Change-Effect 'c3033.s2.1' 'status' 'AttackMomentum'};rejection='^Invalid fixed passive, attack completion or debuff duration effect: c3033\.s2\.1\.$'},
        @{name='unbuffed_chance_wrong_phase';mutate={Change-Effect 'c3034.s1.2' 'phase' 'after_attack'};rejection='^Battle attack-origin or mode condition is invalid for c3034\.s1\.2\.$'},
        @{name='hit_readiness_wrong_recipient';mutate={Change-Effect 'c3021.s2.1' 'recipient' 'allies'};rejection='^Invalid fixed passive, attack completion or debuff duration effect: c3021\.s2\.1\.$'}
    )
}
if (@($heroInput | Where-Object id -CEQ 'c3041').Count -eq 1) {
    $reactiveError='^Invalid reactive aura, grouped proc or cast-start fact effect: '
    $cases += @(
        @{name='native_binding_inspection_wrong_slot';mutate={Change-Skill 'c3051.s3' 'presentationId' 'c_staff_fire_skill_02'};rejection='^Battle skill presentation does not match the imported graph for c3051\.s3\.$'},
        @{name='native_binding_shared_graph_wrong_slot';mutate={Change-Skill 'c3041.s3' 'presentationId' 'c_magicbook_fire_skill_01'};rejection='^Battle skill presentation does not match the imported graph for c3041\.s3\.$'},
        @{name='all_target_guard_wrong_condition';mutate={Change-Effect 'c3045.s2.1' 'condition' 'caster_buffed'};rejection='^Battle triggered effect arguments are invalid for c3045\.s2\.1\.$'},
        @{name='all_target_guard_bad_value';mutate={Change-Effect 'c3045.s2.1' 'value' 3001};rejection=($reactiveError+'c3045\.s2\.1\.$')},
        @{name='received_healing_wrong_recipient';mutate={Change-Effect 'c3055.s2.1' 'recipient' 'self'};rejection=($reactiveError+'c3055\.s2\.1\.$')},
        @{name='received_healing_zero_value';mutate={Change-Effect 'c3055.s2.1' 'value' 0};rejection=($reactiveError+'c3055\.s2\.1\.$')},
        @{name='nonattack_readiness_wrong_value';mutate={Change-Effect 'c3055.s2.2' 'value' 3000};rejection=($reactiveError+'c3055\.s2\.2\.$')},
        @{name='other_ally_readiness_wrong_chance';mutate={Change-Effect 'c3043.s2.1' 'chanceBp' 5000};rejection=($reactiveError+'c3043\.s2\.1\.$')},
        @{name='other_ally_readiness_wrong_condition';mutate={Change-Effect 'c3043.s2.1' 'condition' 'none'};rejection=($reactiveError+'c3043\.s2\.1\.$')},
        @{name='ally_death_cooldown_wrong_value';mutate={Change-Effect 'c3043.s2.2' 'value' 4};rejection=($reactiveError+'c3043\.s2\.2\.$')},
        @{name='attacked_group_wrong_cooldown';mutate={Change-Skill 'c3051.s2' 'cooldownTurns' 2};rejection='^Grouped attacked buffs require one-turn cooldown, original barrier coefficient and ordered pair for c3051\.s2\.$'},
        @{name='attacked_group_wrong_barrier';mutate={Change-Skill 'c3051.s2' 'casterAttackBarrierBp' 5000};rejection='^Grouped attacked buffs require one-turn cooldown, original barrier coefficient and ordered pair for c3051\.s2\.$'},
        @{name='attacker_burn_wrong_status';mutate={Change-Effect 'c3051.s2.3' 'status' 'Poison'};rejection=($reactiveError+'c3051\.s2\.3\.$')},
        @{name='attacker_burn_dead_recipient';mutate={Change-Effect 'c3051.s2.3' 'recipient' 'dead_allies'};rejection='^Battle triggered effect arguments are invalid for c3051\.s2\.3\.$'},
        @{name='group_cleanse_low_chance';mutate={Change-Effect 'c3053.s2.1' 'chanceBp' 7999};rejection=($reactiveError+'c3053\.s2\.1\.$')},
        @{name='group_cleanse_multiple_recipients';mutate={Change-Effect 'c3053.s2.1' 'turns' 2};rejection=($reactiveError+'c3053\.s2\.1\.$')},
        @{name='group_cleanse_multiple_debuffs';mutate={Change-Effect 'c3053.s2.1' 'value' 2};rejection=($reactiveError+'c3053\.s2\.1\.$')},
        @{name='fact_healing_wrong_condition';mutate={Change-Effect 'c3041.s2.1' 'condition' 'recipient_started_alive'};rejection='^Battle source-derived effect arguments are invalid for c3041\.s2\.1\.$'},
        @{name='fact_team_heal_wrong_skill_target';mutate={Change-Skill 'c3042.s2' 'target' 'one_ally'};rejection='^Battle attack-origin or mode condition is invalid for c3042\.s2\.2\.$'},
        @{name='active_awakened_cooldown_wrong_phase';mutate={Change-Effect 'c3053.s3.2' 'phase' 'after_attack'};rejection=($reactiveError+'c3053\.s3\.2\.$')},
        @{name='active_awakened_cooldown_wrong_value';mutate={Change-Effect 'c3053.s3.2' 'value' 2};rejection=($reactiveError+'c3053\.s3\.2\.$')}
    )
}
if (@($heroInput | Where-Object id -CEQ 'c3061').Count -eq 1) {
    $typed='^Invalid B06 typed effect arguments: '
    $pair='^Invalid B06 source effect pairing: '
    $enhance='^Invalid B06 enhancement value or consumer: '
    $cases += @(
        @{name='b06_power_wrong_value';mutate={Change-Effect 'c3063.s1.2' 'value' 9000};rejection=($typed+'c3063\.s1\.2\.$')},
        @{name='b06_focus_wrong_duration';mutate={Change-Effect 'c3063.s3.1' 'turns' 2};rejection=($typed+'c3063\.s3\.1\.$')},
        @{name='b06_poison_wrong_duration';mutate={Change-Effect 'c3063.s1.3' 'turns' 3};rejection=($typed+'c3063\.s1\.3\.$')},
        @{name='b06_focus_missing_third_poison';mutate={Remove-Effect 'c3063.s1.5'};rejection=($pair+'c3063\.s1\.$')},
        @{name='b06_focus_extension_overlap';mutate={Change-Effect 'c3063.s2.2' 'value' 2};rejection=($typed+'c3063\.s2\.2\.$')},
        @{name='b06_sleep_overlap';mutate={Change-Effect 'c3073.s3.3' 'condition' 'recipient_started_asleep'};rejection=($pair+'c3073\.s3\.$')},
        @{name='b06_sleep_wrong_awakened_value';mutate={Change-Effect 'c3073.s3.4' 'value' 1000};rejection=($typed+'c3073\.s3\.4\.$')},
        @{name='b06_targeted_wrong_multiplier';mutate={Change-Effect 'c3065.s1.2' 'value' 1500};rejection=($typed+'c3065\.s1\.2\.$')},
        @{name='b06_random_enemy_wrong_turns';mutate={Change-Effect 'c3065.s2.1' 'turns' 3};rejection=($typed+'c3065\.s2\.1\.$')},
        @{name='b06_random_enemy_wrong_strength';mutate={Change-Effect 'c3065.s2.1' 'value' 0};rejection=($typed+'c3065\.s2\.1\.$')},
        @{name='b06_revive_wrong_recipient';mutate={Change-Effect 'c3072.s3.3' 'recipient' 'targets'};rejection=($typed+'c3072\.s3\.3\.$')},
        @{name='b06_revive_before_team_heal';mutate={Swap-EffectOrder 'c3072.s3.2' 'c3072.s3.3'};rejection=($pair+'c3072\.s3\.$')},
        @{name='b06_debuff_missing_speed';mutate={Remove-Effect 'c3074.s2.2'};rejection=($pair+'c3074\.s2\.$')},
        @{name='b06_extra_turn_wrong_chance';mutate={Change-Effect 'c3074.s1.2' 'chanceBp' 2000};rejection=($typed+'c3074\.s1\.2\.$')},
        @{name='b06_cleanse_before_transfer';mutate={Swap-EffectOrder 'c3074.s3.2' 'c3074.s3.3'};rejection=($pair+'c3074\.s3\.$')},
        @{name='b06_death_missing_readiness';mutate={Remove-Effect 'c3075.s2.3'};rejection=($pair+'c3075\.s2\.$')},
        @{name='b06_outgoing_wrong_rate';mutate={Change-Effect 'c3075.s2.1' 'value' 5000};rejection=($typed+'c3075\.s2\.1\.$')},
        @{name='b06_burn_health_bonus_wrong_value';mutate={Change-Effect 'c3061.s2.3' 'value' 351};rejection=($pair+'c3061\.s2\.$')},
        @{name='b06_defense_up_wrong_strength';mutate={Change-Effect 'c3071.s3.4' 'value' 5000};rejection=($pair+'c3071\.s3\.$')},
        @{name='b06_extra_turn_flattened_channel';mutate={Change-Enhancement 'c3074.s1.e4' 'value' 400};rejection=($enhance+'c3074\.s1\.e4\.$')},
        @{name='b06_outgoing_wrong_enhancement';mutate={Change-Enhancement 'c3075.s2.e2' 'value' 500};rejection=($enhance+'c3075\.s2\.e2\.$')},
        @{name='b06_outgoing_damage_enhancement';mutate={Change-Enhancement 'c3075.s2.e2' 'kind' 'damage_bp'};rejection=($enhance+'c3075\.s2\.e2\.$')}
    )
}
$sourceHashes=[ordered]@{}
$sourceBytes=0L
foreach($name in $inputs){
    $path=Resolve-NamePath -Path (Join-Path $JsonDir $name)
    $sourceHashes[$name]=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
    $sourceBytes+=(Get-Item -LiteralPath $path).Length
}
$extraPaths=@($catalogPath,$messagesPath,(Join-Path $Repo 'Tools/Config/ValidatBattCatal7888.ps1'),
    (Resolve-NamePath -Path (Join-Path $Repo 'Config/Tables/battle_skills.csv')),
    (Resolve-NamePath -Path (Join-Path $Repo 'Config/BattleText/original-zhs.json')))
foreach($path in $extraPaths){$sourceHashes[$path]=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()}
$drive=[IO.DriveInfo]::new([IO.Path]::GetPathRoot($OutputDirectory))
if($drive.AvailableFreeSpace -lt (3GB + $sourceBytes*($cases.Count+3))){throw 'Insufficient room to preserve 3 GiB while running bounded JSON fixtures.'}
[void][IO.Directory]::CreateDirectory($OutputDirectory)
$run=Join-Path $OutputDirectory ('run-'+[Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($run)
$results=[Collections.Generic.List[object]]::new()
function Save-Receipt {
    $receipt=[ordered]@{schemaVersion=1;status='ACTUAL_EXPORT_BOUNDS';utc=[DateTime]::UtcNow.ToString('o');repo=$Repo;jsonDir=$JsonDir;runDirectory=$run;heroCount=$heroInput.Count;sourceHashes=$sourceHashes;copiedFilesPerCase=$inputs;cases=@($results.ToArray());formalExportInvoked=$true;sdkLubanUnityDatabaseInvoked=$false}
    [IO.File]::WriteAllText((Join-Path $run 'Receipt.json'),($receipt|ConvertTo-Json -Depth 12)+[char]10,[Text.UTF8Encoding]::new($false))
}
foreach($case in $cases){
    $caseDirectory=Join-Path $run $case.name
    [void][IO.Directory]::CreateDirectory($caseDirectory)
    foreach($name in $inputs){Copy-Item -LiteralPath (Resolve-NamePath -Path (Join-Path $JsonDir $name)) -Destination (Join-Path $caseDirectory $name)}
    # Mutation/setup errors occur outside the expected rejection catch.
    & $case.mutate
    $message=$null;$rejected=$false;$started=[DateTime]::UtcNow
    try { Export-BattleCatalog -Repo $Repo -JsonDir $caseDirectory -CharacterCatalog $catalog -CharacterMessages $labMessages }
    catch { $rejected=$true;$message=$_.Exception.Message }
    $expectedReject=$null-ne$case.rejection
    $passed=if($expectedReject){$rejected -and $message -cmatch $case.rejection}else{-not $rejected}
    $outputSha=$null
    if(-not $expectedReject -and $passed){
        $output=Join-Path $caseDirectory 'battle-catalog.json'
        $actual=Get-Content -LiteralPath $output -Raw -Encoding UTF8|ConvertFrom-Json
        if(@($actual.heroes).Count-ne$heroInput.Count -or @($actual.skills|Where-Object{-not $_.hidden}).Count-ne($heroInput.Count*3)){
            throw 'Baseline Export output does not preserve three public skills per actual hero.'
        }
        $outputSha=(Get-FileHash -LiteralPath $output -Algorithm SHA256).Hash.ToLowerInvariant()
    }
    $results.Add([pscustomobject]@{name=$case.name;expectedReject=$expectedReject;expectedMessagePattern=$case.rejection;actualRejected=$rejected;message=$message;passed=$passed;outputSha256=$outputSha;elapsedMs=[int]([DateTime]::UtcNow-$started).TotalMilliseconds})
    Save-Receipt
    Write-Output ("{0}: {1}" -f $case.name,$(if($passed){'PASS'}else{'FAIL '+$message}))
    if($case.name-ceq'baseline100' -and -not $passed){throw "Baseline full Export failed; negative tests are not valid: $message"}
}
foreach($name in $inputs){if((Get-FileHash -LiteralPath (Resolve-NamePath -Path (Join-Path $JsonDir $name)) -Algorithm SHA256).Hash.ToLowerInvariant()-cne$sourceHashes[$name]){throw "Generated input changed during full Export regression: $name"}}
foreach($path in $extraPaths){if((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()-cne$sourceHashes[$path]){throw "Source changed during full Export regression: $path"}}
$failed=@($results|Where-Object{-not $_.passed})
if($failed.Count){throw "Battle catalog full Export bounds failed: $($failed.Count) of $($results.Count). Receipt: $run"}
Write-Output ("Battle catalog full Export bounds passed: {0} cases; actual {1} heroes; receipt {2}" -f $results.Count,$heroInput.Count,$run)
