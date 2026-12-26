#requires -Version 7.0
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
Add-Type -Path (Join-Path $repo 'Assets/Game/Editor/ReplayInputs.cs')
$root = Join-Path $repo ('.artifacts/ReplayTests/Run' + [Guid]::NewGuid().ToString('N'))
$inputs = [AstralOath.Editor.ReplayInputs]::Paths($repo)
foreach ($path in $inputs) {
    $copy = Join-Path $root $path
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($copy))
    [IO.File]::Copy((Join-Path $repo $path), $copy)
}
$hash = [AstralOath.Editor.ReplayInputs]::Fingerprint($root)
$id = [AstralOath.Editor.ReplayInputs]::ArchiveId($hash)
if ($hash -cne [AstralOath.Editor.ReplayInputs]::Fingerprint($repo) -or $id -cnotmatch '^[a-f0-9]{32}$') {
    throw 'Mirror or platform changed the compatibility identity.'
}
if ([AstralOath.Editor.ReplayInputs]::ArchiveId([AstralOath.Editor.ReplayInputs]::R82) -cne 'ad1c952dbda14c01b906a3b85c762a3c') {
    throw 'The R82 replay baseline is not pinned.'
}
foreach ($path in 'Config/Tables/battle_messages.csv','Assets/Game/Editor/Ui.cs','Shared/ComAstraloathShared/Runtime/Battle/BloomCost.cs') {
    $copy = Join-Path $root $path
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($copy))
    [IO.File]::WriteAllText($copy,'unrelated change')
}
if ([AstralOath.Editor.ReplayInputs]::Fingerprint($root) -cne $hash) { throw 'UI or growth cost invalidated battle records.' }
foreach ($path in 'Config/Tables/battle_skills.csv','Config/Tables/battle_skill_effects.csv','Config/Tables/battle_skill_enhancements.csv',
    'Config/Tables/artifact_templates.csv','Config/Monsters/Catalog.json','Config/ArenaFrenzy/Catalog.json',
    'Shared/ComAstraloathShared/Runtime/Battle/BattleSkillResolver.cs','Shared/ComAstraloathShared/Runtime/Battle/BattleTargeting.cs') {
    $file = Join-Path $root $path
    $before = [IO.File]::ReadAllText($file)
    [IO.File]::WriteAllText($file,$before.Replace([string][char]13,''))
    if ([AstralOath.Editor.ReplayInputs]::Fingerprint($root) -cne $hash) { throw "Line endings changed identity for $path" }
    [IO.File]::AppendAllText($file, 'rule change')
    $next = [AstralOath.Editor.ReplayInputs]::Fingerprint($root)
    if ([AstralOath.Editor.ReplayInputs]::ArchiveId($next) -ceq $id) { throw "Missing rule change for $path" }
    [IO.File]::WriteAllText($file,$before)
}
# 在隔离副本中核对一次仅含指定差异的改动，结束后恢复原文。
# Relative (string) 是相对路径，First、Next (string) 是改动前后文本，Same (bool) 指示是否兼容，
# Label (string) 为测试场景。无返回值，异常情况汇总到 failures 以便一次核对所有边界。
function Assert-ReplayChange([string]$Relative, [string]$First, [string]$Next, [bool]$Same, [string]$Label) {
    if ($First -ceq $Next) { throw "Empty fixture change: $Label" }
    $copy = Join-Path $root $Relative
    $originalBytes = [IO.File]::ReadAllBytes($copy)
    try {
        [IO.File]::WriteAllText($copy,$First)
        $a = [AstralOath.Editor.ReplayInputs]::Fingerprint($root)
        [IO.File]::WriteAllText($copy,$Next)
        $b = [AstralOath.Editor.ReplayInputs]::Fingerprint($root)
        if (($a -ceq $b) -ne $Same -or
            ([AstralOath.Editor.ReplayInputs]::ArchiveId($a) -ceq [AstralOath.Editor.ReplayInputs]::ArchiveId($b)) -ne $Same) {
            $failures.Add($Label)
        }
    } finally {
        [IO.File]::WriteAllBytes($copy,$originalBytes)
    }
}

$failures = [Collections.Generic.List[string]]::new()
$artifact = 'Config/Tables/artifact_templates.csv'
$skill = 'Config/Tables/battle_skills.csv'
$match = 'Shared/ComAstraloathShared/Runtime/Battle/BattleMatch.cs'
# 使用合成测试行，覆盖带双引号、换行和逗号的说明，以及新出现的未知列。
$artRow = "##,id,name,heroClass,stars,icon,description,baseAttack,baseHealth,effect,effectBase,effectMax,secondaryBase,secondaryMax,canSummon,canUseBottle,sellGold,sellPowder,futureRule`n" +
    ',a1,Name,knight,5,icon_1,Text,15,35,attack,100,200,300,400,true,false,5500,3,unknown' + "`n"
$description = $artRow.Replace('Text',('"Line,1 ""quoted""' + "`n" + 'Line,2"'))
Assert-ReplayChange $artifact $artRow ($artRow.Replace('5500,3','6300,4')) $true 'artifact sale'
Assert-ReplayChange $artifact $artRow $description $true 'quoted description'
Assert-ReplayChange $artifact $artRow ($artRow.Replace('Name','New').Replace('icon_1','icon_2').Replace('true,false','false,true')) $true 'artifact display and inventory'
foreach ($part in 'a1','knight','5','15','35','attack','100','200','300','400','unknown') {
    $fields = $description.TrimEnd([char]10).Split(',')
    $index = [Array]::IndexOf($fields,$part)
    if ($index -lt 0) { throw "Missing rule field $part" }
    $fields[$index] += '0'
    Assert-ReplayChange $artifact $description (($fields -join ',') + "`n") $false "artifact rule $part"
}
Assert-ReplayChange $artifact $artRow ($artRow.Replace('Text','Text,new')) $false 'ambiguous field count'
Assert-ReplayChange $artifact $artRow ($artRow.Replace('Text','"unfinished')) $false 'unclosed quoted field'
$skillRow = "##,id,iconAsset,speedUpIconAsset,alternateIconAsset,presentationId,target,attackRateBp`n,s1,main,fast,alt,anim,one,9000`n"
Assert-ReplayChange $skill $skillRow ($skillRow.Replace('main,fast,alt','new,other,icon')) $true 'skill icons'
foreach ($part in 's1','anim','one','9000') {
    Assert-ReplayChange $skill $skillRow ($skillRow.Replace($part,$part+'0')) $false "skill rule $part"
}
$code = "class X {`n    int P => 42;`n}`n"
Assert-ReplayChange $match $code ("// text`n"+$code) $true 'new comment line'
Assert-ReplayChange $match ("  // A`n"+$code) ("  // B`n"+$code) $true 'edited comment line'
Assert-ReplayChange $match $code ($code.Replace('42','24')) $false 'actual code'
foreach ($expr in '"http://A"', '$"//A"', ('@"first'+"`n"+'//A'+"`n"+'last"'), ('@$"first'+"`n"+'//A'+"`n"+'last"'),
    ('"""'+"`n"+'//A'+"`n"+'"""'), ("/*`n//*/ int A = 7;`n")) {
    $literal = 'class X { string S = ' + $expr + '; }'
    Assert-ReplayChange $match $literal ($literal.Replace('A','B')) $false 'comment-like data or code'
}
$header = "##,id,iconAsset,speedUpIconAsset,alternateIconAsset,presentationId,target,attackRateBp"
$duplicate = $skillRow.Replace($header, $header.Replace("target","iconAsset"))
Assert-ReplayChange $skill $duplicate ($duplicate.Replace('one','all')) $false 'duplicate column falls back to full source'
$block = "class X { /*`n//*/ int A = 7;`n}"
Assert-ReplayChange $match $block ($block.Replace('7','9')) $false 'comment end followed by code'
$unicode = "class X {`n// note" + [char]0x2028 + "int P = 4;`n}"
Assert-ReplayChange $match $unicode ($unicode.Replace('4','6')) $false 'Unicode line separator'
if ($failures.Count) { throw ("Replay contract failures: " + ($failures -join ', ')) }
if ([AstralOath.Editor.ReplayInputs]::ArchiveId("285ab99bcff7093bbda9da73f44537b626b9eed776c6e399a531d8c1f886cf4e") -cne 'ad1c952dbda14c01b906a3b85c762a3c') {
    throw 'The normalized R82/R83 rules must retain their deployed record identity.'
}
if ([AstralOath.Editor.ReplayInputs]::Fingerprint($root) -cne $hash) { throw 'Fixture restoration failed.' }
[IO.File]::WriteAllText((Join-Path $root 'Shared/ComAstraloathShared/Runtime/Battle/NewRule.cs'),'rule')
if ([AstralOath.Editor.ReplayInputs]::Fingerprint($root) -ceq $hash) { throw 'New battle rule was ignored.' }
"Replay inputs passed ($($inputs.Count) files, $id)."
