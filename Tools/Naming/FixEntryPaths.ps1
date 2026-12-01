param([Parameter(Mandatory)][string]$Repository)
$ErrorActionPreference='Stop'
$audit=Get-Content -LiteralPath (Join-Path $Repository '.artifacts/naming-audit/AppliedIo/SourceAudit.json') -Raw -Encoding UTF8|ConvertFrom-Json
$count=0
foreach($row in $audit.Files|Where-Object Path -like '*.ps1'){
    $file=Join-Path $Repository $row.Path;$source=[IO.File]::ReadAllText($file)
    $tokens=$null;$errors=$null;$tree=[Management.Automation.Language.Parser]::ParseInput($source,[ref]$tokens,[ref]$errors)
    if($errors.Count){throw $row.Path}
    $inserts=[Collections.Generic.List[int]]::new()
    foreach($cmd in $tree.FindAll({param($n) $n -is [Management.Automation.Language.CommandAst] -and $n.GetCommandName() -in @('Remove-Item','Move-Item','Rename-Item')},$true)){
        foreach($call in $cmd.FindAll({param($n) $n -is [Management.Automation.Language.CommandAst] -and $n.GetCommandName() -eq 'Resolve-NamePath'},$true)){
            if($call.Extent.Text.Contains(' -Write') -and -not $call.Extent.Text.Contains(' -Entry')){$inserts.Add($call.Extent.EndOffset)}
        }
    }
    foreach($operation in $tree.FindAll({param($n) $n -is [Management.Automation.Language.InvokeMemberExpressionAst] -and $n.Static -and $n.Expression.Extent.Text -match '(?i)(?:IO\.)?(?:File|Directory)\]$' -and $n.Member.Extent.Text -in @('Delete','Move','Replace')},$true)){
        foreach($call in $operation.FindAll({param($n) $n -is [Management.Automation.Language.CommandAst] -and $n.GetCommandName() -eq 'Resolve-NamePath'},$true)){
            if($call.Extent.Text.Contains(' -Write') -and -not $call.Extent.Text.Contains(' -Entry')){$inserts.Add($call.Extent.EndOffset)}
        }
    }
    foreach($at in $inserts|Sort-Object -Unique -Descending){$source=$source.Insert($at,' -Entry');$count++}
    $raw=[IO.File]::ReadAllBytes($file);[IO.File]::WriteAllText($file,$source,[Text.UTF8Encoding]::new(($raw|Select-Object -First 3) -join ',' -eq '239,187,191'))
}
Write-Output "Explicit entry operations: $count"
