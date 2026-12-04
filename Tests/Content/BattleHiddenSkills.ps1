#requires -Version 7.0
$ErrorActionPreference='Stop'
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
. (Join-Path $repo 'Tools/Config/ValidatBattCatal7888.ps1')
function Skill([int]$slot,[bool]$hidden=$false) { [pscustomobject]@{id="c3012.s$slot";heroId='c3012';slot=$slot;hidden=$hidden;target='one_enemy';cooldownTurns=0;soulBurnCost=0} }
function Reject([object[]]$skills,[object[]]$enhancements=@()) {
    $rejected=$false
    try { Confirm-BattleSkillVisibility -HeroId c3012 -Skills $skills -Enhancements $enhancements } catch { $rejected=$true }
    if(-not $rejected){throw 'Invalid public/hidden skill contract was accepted.'}
}
$public=@((Skill 1),(Skill 2),(Skill 3))
# The valid hidden follow-up must preserve exactly three public buttons.
Confirm-BattleSkillVisibility -HeroId c3012 -Skills ($public+@((Skill 4 $true)))
# Old catalog documents omit hidden and still expose the same three skills.
$legacy=$public|ForEach-Object { [pscustomobject]@{id=$_.id;heroId=$_.heroId;slot=$_.slot;target=$_.target;cooldownTurns=0;soulBurnCost=0} }
Confirm-BattleSkillVisibility -HeroId c3012 -Skills $legacy
Reject ($public+@((Skill 4)))
Reject @((Skill 1),(Skill 2),(Skill 3 $true))
Reject ($public+@((Skill 4 $true),(Skill 4 $true)))
$burn=Skill 4 $true;$burn.soulBurnCost=10;Reject ($public+@($burn))
$cooldown=Skill 4 $true;$cooldown.cooldownTurns=1;Reject ($public+@($cooldown))
Reject ($public+@((Skill 4 $true))) @([pscustomobject]@{skillId='c3012.s4';step=1})
Write-Output 'Hidden skill contract passed: two valid documents and six invalid boundary cases.'
