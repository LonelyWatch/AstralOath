#requires -Version 7.0
[CmdletBinding()]
param([string]$Repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..')),
      [string]$JsonDir,
      [string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
$Repo = [IO.Path]::GetFullPath($Repo)
if (!$JsonDir) { $JsonDir = Join-Path $Repo '.artifacts/config/json' }
if (!$OutputDirectory) { $OutputDirectory = Join-Path $Repo '.artifacts/ConfigMessageLf' }
$JsonDir = [IO.Path]::GetFullPath($JsonDir)
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
$artifactRoot = [IO.Path]::GetFullPath((Join-Path $Repo '.artifacts')) + [IO.Path]::DirectorySeparatorChar
if (!$OutputDirectory.StartsWith($artifactRoot, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Message newline regression outputs must stay below the owning project artifacts directory.'
}
. (Join-Path $Repo 'Tools/Config/ValidatBattCatal7888.ps1')
$inputs = @('battle_battleheroes.json','battle_battlegrowthpresets.json','battle_battleawakeningsteps.json',
    'battle_battlespecialties.json','battle_battleskills.json','battle_battleskilleffects.json',
    'battle_battleskillenhancements.json')
$catalog = Get-Content -LiteralPath (Resolve-NamePath -Path (Join-Path $JsonDir 'characterlab-catalog-runtime.json')) -Raw -Encoding UTF8 | ConvertFrom-Json
$labMessages = @(Get-Content -LiteralPath (Resolve-NamePath -Path (Join-Path $JsonDir 'characterlab_messages.json')) -Raw -Encoding UTF8 | ConvertFrom-Json)
$baseline = Get-Content -LiteralPath (Resolve-NamePath -Path (Join-Path $JsonDir 'battle-catalog.json')) -Raw -Encoding UTF8 | ConvertFrom-Json
$sourcePath = Resolve-NamePath -Path (Join-Path $Repo 'Config/Tables/battle_messages.csv')
$sourceBefore = (Get-FileHash -LiteralPath $sourcePath -Algorithm SHA256).Hash
$csv = [IO.File]::ReadAllText($sourcePath)
# These are controlled physical CSV inputs; parsing must preserve quoted multiline field identity.
$lfCsv = $csv.Replace("`r`n", "`n")
$fixtures = [ordered]@{Lf = $lfCsv; Crlf = $lfCsv.Replace("`n", "`r`n")}
$parsed = @{}
$outputs = @{}
foreach ($name in $fixtures.Keys) {
    $directory = Join-Path $OutputDirectory $name
    [void][IO.Directory]::CreateDirectory($directory)
    [IO.File]::WriteAllText((Join-Path $directory 'Messages.csv'), $fixtures[$name], [Text.UTF8Encoding]::new($false))
    foreach ($inputName in $inputs) {
        [IO.File]::Copy((Resolve-NamePath -Path (Join-Path $JsonDir $inputName)), (Join-Path $directory $inputName), $true)
    }
    $parsed[$name] = @(($fixtures[$name] -replace '\A##,', 'note,') | ConvertFrom-Csv |
        ForEach-Object { [pscustomobject][ordered]@{key=$_.key;zhCn=$_.zhCn} })
    [IO.File]::WriteAllText((Join-Path $directory 'battle_battlemessages.json'),
        (ConvertTo-Json -InputObject $parsed[$name] -Depth 10) + [char]10, [Text.UTF8Encoding]::new($false))
    # Exercise the real runtime catalog builder, source-text/art validation and serializer.
    Export-BattleCatalog -Repo $Repo -JsonDir $directory -CharacterCatalog $catalog -CharacterMessages $labMessages
    $outputs[$name] = Join-Path $directory 'battle-catalog.json'
}
$crlfRows = @($parsed.Crlf | Where-Object {$_.zhCn.Contains("`r`n")})
if (!$crlfRows.Count -or @($parsed.Lf | Where-Object {$_.zhCn.Contains("`r")}).Count) {
    throw 'Regression setup requires actual quoted multiline CSV cells preserved by the input parser.'
}
$lfRuntime = [IO.File]::ReadAllText($outputs.Lf) | ConvertFrom-Json
$crlfRuntime = [IO.File]::ReadAllText($outputs.Crlf) | ConvertFrom-Json
$lfHash = (Get-FileHash -LiteralPath $outputs.Lf -Algorithm SHA256).Hash
$crlfHash = (Get-FileHash -LiteralPath $outputs.Crlf -Algorithm SHA256).Hash
$expected = $parsed.Lf
$actual = @($lfRuntime.messages | Select-Object -First $expected.Count)
$unchanged = $actual.Count -eq $expected.Count
for ($i = 0; $i -lt $expected.Count; $i++) {
    if ($actual[$i].key -cne $expected[$i].key -or $actual[$i].zhCn -cne $expected[$i].zhCn) { $unchanged = $false; break }
}
$sourceUnchanged = (Get-FileHash -LiteralPath $sourcePath -Algorithm SHA256).Hash -ceq $sourceBefore
$remainingCr = @($crlfRuntime.messages | Where-Object {$_.zhCn.Contains("`r")}).Count
$outsideMessagesUnchanged = $true
foreach ($property in $lfRuntime.PSObject.Properties | Where-Object Name -CNE 'messages') {
    if ((ConvertTo-Json -InputObject $property.Value -Depth 30 -Compress) -cne
        (ConvertTo-Json -InputObject $baseline.($property.Name) -Depth 30 -Compress)) { $outsideMessagesUnchanged = $false; break }
}
$receipt = [ordered]@{sourceSha256=$sourceBefore;sourceMessageRows=$expected.Count;quotedMultilineRows=$crlfRows.Count;
    lfSha256=$lfHash;crlfSha256=$crlfHash;identicalExportBytes=$lfHash -ceq $crlfHash;
    chineseTextAndOrderUnchanged=$unchanged;otherCatalogFieldsUnchanged=$outsideMessagesUnchanged;sourceUnchanged=$sourceUnchanged;remainingCrMessages=$remainingCr}
[IO.File]::WriteAllText((Join-Path $OutputDirectory 'Receipt.json'), ($receipt | ConvertTo-Json -Depth 5) + [char]10, [Text.UTF8Encoding]::new($false))
$receipt | ConvertTo-Json -Depth 5
if (!$receipt.identicalExportBytes -or !$unchanged -or !$outsideMessagesUnchanged -or !$sourceUnchanged -or $remainingCr -ne 0) {
    throw 'Quoted LF and CRLF battle messages must export identical canonical LF bytes without changing text or order.'
}
