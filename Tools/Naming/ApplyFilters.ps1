param([Parameter(Mandatory)][string]$Repository)
$ErrorActionPreference='Stop'
$review=Get-Content -LiteralPath (Join-Path $Repository '.artifacts/naming-audit/NonCsReview/Review.json') -Raw -Encoding UTF8|ConvertFrom-Json
$changes=[Collections.Generic.List[object]]::new()
foreach($relative in @($review|Where-Object Reason -eq 'PhysicalEnumerationPatternNeedsLogicalReview'|Select-Object -ExpandProperty Path -Unique)){
    if(-not $relative.StartsWith('Tools/') -or $relative.Contains('..')){throw 'Invalid owned tool scope'}
    $file=Join-Path $Repository $relative
    $source=[IO.File]::ReadAllText($file)
    $tokens=$null;$errors=$null
    $tree=[Management.Automation.Language.Parser]::ParseInput($source,[ref]$tokens,[ref]$errors)
    if($errors.Count){throw 'Invalid PowerShell source'}
    $edits=@($tree.FindAll({param($node) $node -is [Management.Automation.Language.CommandAst] -and $node.GetCommandName() -eq 'Get-ChildItem'},$true)|Where-Object{
        @($_.CommandElements|Where-Object{$_ -is [Management.Automation.Language.CommandParameterAst] -and $_.ParameterName -in @('Filter','Include','Exclude')}).Count
    }|ForEach-Object{$_.CommandElements[0].Extent}|Sort-Object StartOffset -Descending)
    foreach($edit in $edits){$source=$source.Substring(0,$edit.StartOffset)+'Get-NameChildItem'+$source.Substring($edit.EndOffset)}
    [IO.File]::WriteAllText($file,$source,[Text.UTF8Encoding]::new(([IO.File]::ReadAllBytes($file)|Select-Object -First 3) -join ',' -eq '239,187,191'))
    $changes.Add([ordered]@{Path=$relative;Calls=$edits.Count})
}
$changes|ConvertTo-Json -Depth 5|Set-Content -LiteralPath (Join-Path $Repository '.artifacts/naming-audit/FiltersApplied.json') -Encoding UTF8
Write-Output ('Logical filters applied: '+($changes.Calls|Measure-Object -Sum).Sum)
