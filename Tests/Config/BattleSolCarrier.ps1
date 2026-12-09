#requires -Version 7.0
$ErrorActionPreference='Stop'
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
. (Join-Path $repo 'Tools/Config/ValidatBattCatal7888.ps1')
function ReadRows($name){([IO.File]::ReadAllText((Join-Path $repo "Config/Tables/$name.csv")) -replace '\A##,','note,')|ConvertFrom-Csv}
$skills=@(ReadRows battle_skills);$effects=@(ReadRows battle_skill_effects)
foreach($skill in $skills){$skill.hidden=[bool]::Parse($skill.hidden);foreach($field in 'slot','cooldownTurns','soulGain','soulBurnCost'){$skill.$field=[int]$skill.$field}}
foreach($row in $effects){foreach($field in 'order','turns','value','chanceBp','chanceBonusBp'){$row.$field=[int]$row.$field}}
$carrier=$skills|Where-Object id -CEQ 'c1092.s2'
foreach($id in @('c1092.s2','c1092.s5','c1092.s6')){
 $skill=$skills|Where-Object id -CEQ $id;$program=@($effects|Where-Object skillId -CEQ $id)
 if(-not (Confirm-BattleSolCarrier -Skill $skill -Program $program -Skills $skills -Effects $effects)){throw "Missing positive Sol activation: $id"}
}
$negativeCount=0
function Reject($testSkills,$testEffects){
 $rejected=$false;try{Confirm-BattleSolCarrier -Skill $carrier -Program @() -Skills $testSkills -Effects $testEffects|Out-Null}catch{$rejected=$true}
 if(-not $rejected){throw 'Malformed Sol carrier was accepted'}
 $script:negativeCount++
}
foreach($id in @('c1092.s4','c1092.s5','c1092.s6')){Reject @($skills|Where-Object id -CNE $id) $effects}
foreach($id in @('c1092.s5','c1092.s6')){
 $copies=@($skills|ForEach-Object {$_.PSObject.Copy()});($copies|Where-Object id -CEQ $id).cooldownTurns=1;Reject $copies $effects
}
Reject $skills @($effects|Where-Object { -not ($_.skillId -ceq 'c1092.s4' -and $_.operation -ceq 'inherit_skill_ranks') })
$copies=@($effects|ForEach-Object {$_.PSObject.Copy()});($copies|Where-Object {$_.skillId -ceq 'c1092.s4' -and $_.operation -ceq 'inherit_skill_ranks'}).value=1;Reject $skills $copies
$copies=@($effects|ForEach-Object {$_.PSObject.Copy()});($copies|Where-Object skillId -CEQ 'c1092.s5').value=3;Reject $skills $copies
$other=$carrier.PSObject.Copy();$other.id='c1001.s2';$other.heroId='c1001'
if(Confirm-BattleSolCarrier -Skill $other -Program @() -Skills $skills -Effects $effects){throw 'Other empty passive gained the Sol exemption'}
$negativeCount++
Write-Output "Sol carrier passed: 3 source positive activations and $negativeCount rejected mutations/exemptions."
