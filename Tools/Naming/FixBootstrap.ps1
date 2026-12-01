param([Parameter(Mandatory)][string]$Repository)
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'NonCsRewrite.ps1')
$audit=Get-Content -LiteralPath (Join-Path $Repository '.artifacts/naming-audit/AppliedIo/SourceAudit.json') -Raw -Encoding UTF8|ConvertFrom-Json
$count=0
foreach($row in $audit.Files|Where-Object Path -like '*.ps1'){
    if(-not $row.Path.StartsWith('Tools/') -or $row.Path.Contains('..')){throw 'Invalid owned tool path'}
    $file=Join-Path $Repository $row.Path
    $source=[IO.File]::ReadAllText($file)
    $pattern="(?m)^\. \(Join-Path \`$PSScriptRoot '([^']*Naming/NonCsRewrite\.ps1)'\)\r?$"
    $match=[regex]::Match($source,$pattern)
    if(-not $match.Success){throw ('Expected exactly one author bootstrap: '+$row.Path)}
    $replacement=Get-NameBootstrapText $match.Groups[1].Value
    if($source.Contains("`r`n")){$replacement=$replacement.Replace("`r`n","`n").Replace("`n","`r`n")}
    $source=$source.Substring(0,$match.Index)+$replacement+$source.Substring($match.Index+$match.Length)
    $raw=[IO.File]::ReadAllBytes($file)
    [IO.File]::WriteAllText($file,$source,[Text.UTF8Encoding]::new(($raw|Select-Object -First 3) -join ',' -eq '239,187,191'))
    $count++
}
Write-Output "Portable author bootstrap applied: $count"
