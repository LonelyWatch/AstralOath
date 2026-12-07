#requires -Version 7.0
[CmdletBinding()]
param(
    [string]$Repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..')),
    [string]$JsonDir = (Join-Path $Repo '.artifacts/config/json'),
    [string]$OutputDirectory = (Join-Path $Repo '.artifacts/battle-release7-bounds')
)
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot '../../Tools/Config/ValidatBattCatal7888.ps1')
. (Join-Path $Repo 'Tools/Naming/NonCsRewrite.ps1')

function ReadRows([string]$Name) {
    @(Get-Content -LiteralPath (Resolve-NamePath -Path (Join-Path $JsonDir $Name)) -Raw -Encoding UTF8 | ConvertFrom-Json)
}
function WriteRows([string]$Name, [object[]]$Rows) {
    [IO.File]::WriteAllText((Join-Path $OutputDirectory $Name), (ConvertTo-Json -InputObject $Rows -Depth 30) + [char]10)
}

# The production validator operates against real old imported assets and source text. Limit this
# fixture to one existing hero to exercise effect validation without copying the whole catalog.
New-Item -ItemType Directory -Force $OutputDirectory | Out-Null
$hero = @(ReadRows 'battle_battleheroes.json' | Where-Object id -CEQ 'c3035')
if ($hero.Count -ne 1) { throw 'Required catalog fixture c3035 is missing.' }
WriteRows 'battle_battleheroes.json' $hero
WriteRows 'battle_battlegrowthpresets.json' @(ReadRows 'battle_battlegrowthpresets.json' | Where-Object id -CEQ $hero[0].growthPresetId)
WriteRows 'battle_battleawakeningsteps.json' @(ReadRows 'battle_battleawakeningsteps.json' | Where-Object heroId -CEQ 'c3035')
WriteRows 'battle_battlespecialties.json' @()
WriteRows 'battle_battleskills.json' @(ReadRows 'battle_battleskills.json' | Where-Object heroId -CEQ 'c3035')
$enhancements = @(ReadRows 'battle_battleskillenhancements.json' | Where-Object skillId -CMatch '^c3035\.')
WriteRows 'battle_battleskillenhancements.json' $enhancements
WriteRows 'battle_battlemessages.json' @(ReadRows 'battle_battlemessages.json')
$catalog = Get-Content -LiteralPath (Resolve-NamePath -Path (Join-Path $JsonDir 'characterlab-catalog-runtime.json')) -Raw -Encoding UTF8 | ConvertFrom-Json
$messages = @(ReadRows 'characterlab_messages.json')
$effects = @(ReadRows 'battle_battleskilleffects.json' | Where-Object skillId -CMatch '^c3035\.')
$native = @($effects | Where-Object id -CEQ 'c3035.s1.3')
if ($native.Count -ne 1) { throw 'Required damage program fixture is missing.' }

function ExportCase {
    WriteRows 'battle_battleskilleffects.json' $effects
    Export-BattleCatalog -Repo $Repo -JsonDir $OutputDirectory -CharacterCatalog $catalog -CharacterMessages $messages
}

ExportCase
$probe = @($native[0] | Select-Object *)
$native[0].order = 4
$native[0].id = 'c3035.s1.4'
$probe[0].operation = 'skill_damage_enhancement_bp'
$probe[0].phase = 'impact'
$probe[0].status = 'none'
$probe[0].value = 1000
$probe[0].condition = 'none'
$effects += $probe
ExportCase

$invalid = @(
    @{field='recipient'; value='allies'},
    @{field='phase'; value='on_attacked'},
    @{field='status'; value='AttackMomentum'},
    @{field='turns'; value=4},
    @{field='value'; value=0},
    @{field='value'; value=10001},
    @{field='condition'; value='caster_buffed'},
    @{field='chanceBp'; value=9999}
)
foreach ($case in $invalid) {
    $field = $case.field
    $good = $probe[0].$field
    $probe[0].$field = $case.value
    $rejected = $false
    try { ExportCase } catch {
        if ($_.Exception.Message -notmatch 'c3035\.s1\.3') { throw }
        $rejected = $true
    } finally {
        $probe[0].$field = $good
    }
    if (-not $rejected) { throw "Invalid rune enhancement field accepted: $field=$($case.value)." }
}
Write-Output ("B07 validator passed old baseline, new fixed rune enhancement and {0} rejection cases." -f $invalid.Count)

$cooldownRank = @($enhancements | Where-Object id -CEQ 'c3035.s3.e3')
if ($cooldownRank.Count -ne 1 -or $cooldownRank[0].kind -cne 'cooldown_turns' -or $cooldownRank[0].value -ne 1) {
    throw 'Required positive cooldown reduction fixture is missing.'
}
foreach ($invalidValue in @(-1, 0)) {
    $cooldownRank[0].value = $invalidValue
    try {
        WriteRows 'battle_battleskillenhancements.json' $enhancements
        $rejected = $false
        try { ExportCase } catch {
            if ($_.Exception.Message -notmatch 'positive reduction for c3035\.s3\.e3') { throw }
            $rejected = $true
        }
        if (-not $rejected) { throw "Battle validator accepted invalid cooldown reduction $invalidValue." }
    } finally {
        $cooldownRank[0].value = 1
        WriteRows 'battle_battleskillenhancements.json' $enhancements
    }
}
Write-Output 'Battle validator rejected signed negative and zero cooldown reductions.'


function TypedRow($operation, $phase, $recipient, $status, $turns, $value, $condition='none') {
    [pscustomobject]@{id='b07.fixture';operation=$operation;phase=$phase;recipient=$recipient;status=$status
        turns=$turns;value=$value;condition=$condition;chanceBp=10000;chanceBonusStatus='none';chanceBonusBp=0}
}
$attack = [pscustomobject]@{target='one_enemy';cooldownTurns=3;casterDefenseDamageBp=5000;
    casterHealthHealBp=$null;defensePenetrationBp=3000;soulBurnKind='increase_damage'}
$passive = [pscustomobject]@{target='passive';cooldownTurns=1;casterDefenseDamageBp=$null;
    casterHealthHealBp=1200;defensePenetrationBp=$null;soulBurnKind='none'}
$cases = @(
    @{skill=$attack; row=(TypedRow target_speed_damage_ppm impact self none 0 3000 caster_skill_awakened)},
    @{skill=$attack; row=(TypedRow reduce_enemy_soul after_attack targets none 0 20)},
    @{skill=$attack; row=(TypedRow ready_evasion impact self none 0 5000)},
    @{skill=$attack; row=(TypedRow effectiveness_bonus impact self none 0 5000)},
    @{skill=$attack; row=(TypedRow readiness_if_selected_status after_attack other_allies Stun 0 1500)},
    @{skill=$attack; row=(TypedRow defense_penetration impact self none 0 7000 recipient_stunned)},
    @{skill=$passive; row=(TypedRow heal turn_start lowest_two_health_allies none 0 0)},
    @{skill=$passive; row=(TypedRow additional_damage_reduction damage_guard allies none 0 5000 battle_pvp)},
    @{skill=$passive; row=(TypedRow apply_status after_any_unit_defeated self AttackUp 1 5000)},
    @{skill=$passive; row=(TypedRow readiness after_any_unit_defeated self none 0 1500)}
)
$count = 0
foreach ($case in $cases) {
    Confirm-BattleBatch07Effect -Skill $case.skill -Effect $case.row -HasDamage $true
    foreach ($field in @('recipient','status','turns','value','chanceBp','chanceBonusStatus','chanceBonusBp')) {
        $bad = $case.row | Select-Object *
        $bad.$field = switch ($field) {
            recipient { 'enemies' } status { 'Burn' } turns { 9 } value { 100001 }
            chanceBp { 9999 } chanceBonusStatus { 'AttackDown' } chanceBonusBp { 1 }
        }
        $rejected = $false
        try { Confirm-BattleBatch07Effect -Skill $case.skill -Effect $bad -HasDamage $true } catch {
            if ($_.Exception.Message -notmatch '^Invalid B07 typed effect arguments:') { throw }
            $rejected = $true
        }
        if (-not $rejected) { throw "Accepted invalid $field on $($bad.operation)." }
        $count++
    }
}
Write-Output ("B07 typed effect bounds passed: {0} valid cases, {1} invalid parameter boundaries." -f $cases.Count,$count)
