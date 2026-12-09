#requires -Version 7.0
$ErrorActionPreference='Stop'
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
. (Join-Path $repo 'Tools/Config/ValidatBattCatal7888.ps1')
function ReadRows($name){([IO.File]::ReadAllText((Join-Path $repo "Config/Tables/$name.csv")) -replace '\A##,','note,')|ConvertFrom-Csv}
$skill=ReadRows battle_skills|Where-Object id -CEQ 'c2015.s1'
$row=ReadRows battle_skill_effects|Where-Object {$_.skillId -ceq 'c2015.s1' -and $_.operation -ceq 'readiness_if_selected_status'}
foreach($name in 'order','turns','value','chanceBp','chanceBonusBp'){$row.$name=[int]$row.$name}
function Validate($testSkill,$testRow){if(-not (Confirm-BattleBatch08Effect -Skill $testSkill -Effect $testRow)){Confirm-BattleExtendedEffect -Effect $testRow;Confirm-BattleBatch07Effect -Skill $testSkill -Effect $testRow -HasDamage $true}}
Validate $skill $row
$mutations=@(@('phase','impact'),@('recipient','allies'),@('status','Stun'),@('turns',1),@('value',1000),@('chanceBp',5000),@('condition','caster_skill_awakened'))
foreach($mutation in $mutations){$copy=$row.PSObject.Copy();$copy.($mutation[0])=$mutation[1];$rejected=$false;try{Validate $skill $copy}catch{$rejected=$true};if(-not $rejected){throw "Accepted wrong B08 readiness shape: $($mutation[0])"}}
$other=$skill.PSObject.Copy();$other.id='c1001.s1';$rejected=$false;try{Validate $other $row}catch{$rejected=$true};if(-not $rejected){throw 'Other hero gained the Sleep readiness source shape'}
Write-Output 'B08 Sleep readiness passed: 1 real-source positive and 8 rejected source mutations.'
