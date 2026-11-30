#requires -Version 7.4
$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
. (Join-Path $PSScriptRoot 'R53Upgrade.Data.ps1')

$journal = @(Get-ChildItem (Join-Path $repo 'Server/Host/Foundation/Migrations') -Filter '*.sql' | Sort-Object Name | ForEach-Object {
    $sql = [IO.File]::ReadAllText($_.FullName).Replace("`r`n","`n")
    $hash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($sql)))
    "$($_.Name)`t$hash"
})
$data = [ordered]@{arena_player='unchanged';hero_growth_item_config='unchanged'}
Assert-LocalUpgradeSchema 59 $journal $journal $data $data
foreach ($case in 'old-schema','extra-migration','both-journals-altered','changed-player') {
    $before = @($journal)
    $after = @($journal)
    $observed = $data
    switch ($case) {
        'old-schema' { $before = $journal[0..35] }
        'extra-migration' { $after += '038_unexpected.sql' }
        'both-journals-altered' { $before[11] += '0'; $after[11] = $before[11] }
        'changed-player' { $observed = [ordered]@{arena_player='changed';hero_growth_item_config='unchanged'} }
    }
    $rejected = $false
    try { Assert-LocalUpgradeSchema 59 $before $after $data $observed } catch { $rejected = $true }
    if (!$rejected) { throw "R59 accepted $case." }
}
Write-Output 'R59 schema rehearsal passed. All 37 source checksums and unchanged player data were checked, four incompatible fixtures rejected.'

$checkRoot=[IO.Directory]::CreateDirectory((Join-Path $repo '.artifacts/r59-verification/localplay-contract')).FullName
$scratch=[IO.Directory]::CreateDirectory((Join-Path $checkRoot ([guid]::NewGuid().ToString('N')))).FullName
$copy=Join-Path $PSScriptRoot 'Copy-R59TrialBackend.ps1'
try {
    & $copy -TrialRoot $scratch
    & $copy -TrialRoot $scratch -VerifyOnly
    $backend=Join-Path $scratch 'backend'
    if (@(Get-ChildItem -Recurse -File -LiteralPath $backend).Count -ne 15) {throw 'Unexpected clean backend file count.'}
    $shared=Join-Path $backend 'AstralOath.Shared.dll'
    $release=Join-Path $repo '.artifacts/r59-verification/server-publish'
    foreach ($case in 'extra-local-file','missing-file','changed-shared') {
        switch ($case) {
            'extra-local-file' { [IO.File]::WriteAllText((Join-Path $backend 'unpublished.local.json'),'{}') }
            'missing-file' { [IO.File]::Move($shared,(Join-Path $scratch 'saved-shared.dll')) }
            'changed-shared' { [IO.File]::WriteAllBytes($shared,[byte[]](1,2,3)) }
        }
        $rejected=$false
        try { & $copy -TrialRoot $scratch -VerifyOnly } catch { $rejected=$true }
        if (!$rejected) { throw "R59 accepted backend fixture $case." }
        switch ($case) {
            'extra-local-file' { [IO.File]::Delete((Join-Path $backend 'unpublished.local.json')) }
            'missing-file' { [IO.File]::Move((Join-Path $scratch 'saved-shared.dll'),$shared) }
            'changed-shared' { [IO.File]::Copy((Join-Path $release 'AstralOath.Shared.dll'),$shared,$true) }
        }
    }
    & $copy -TrialRoot $scratch -VerifyOnly
} finally {
    if ([IO.Path]::GetDirectoryName($scratch) -ieq $checkRoot -and [IO.Path]::GetFileName($scratch) -cmatch '^[a-f0-9]{32}$') {
        Remove-Item -LiteralPath $scratch -Recurse -Force
    }
}
Write-Output 'R59 clean backend staging and retry passed. Extra, missing and modified files were rejected.'
