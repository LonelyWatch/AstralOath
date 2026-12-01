# AstralOath naming bootstrap
. (& {
    $__nameDirect = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../Naming/NonCsRewrite.ps1'))
    if ([IO.File]::Exists($__nameDirect)) { return $__nameDirect }
    $__nameAnchor = [IO.Path]::GetFullPath($PSScriptRoot)
    while ($__nameAnchor) {
        $__nameCandidate = Join-Path $__nameAnchor 'Tools/Naming/NonCsRewrite.ps1'
        if ([IO.File]::Exists($__nameCandidate)) { return $__nameCandidate }
        $__nameParent = [IO.Directory]::GetParent($__nameAnchor)
        $__nameAnchor = if ($__nameParent) { $__nameParent.FullName } else { '' }
    }
    $__nameRepository = Get-Variable -Name Repository -ValueOnly -ErrorAction SilentlyContinue
    if ($__nameRepository -is [string] -and $__nameRepository) {
        $__nameCandidate = Join-Path $__nameRepository 'Tools/Naming/NonCsRewrite.ps1'
        if ([IO.File]::Exists($__nameCandidate)) { return $__nameCandidate }
    }
    throw 'The owning project naming helper is unavailable.'
})
#requires -Version 7.4
$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
. (Resolve-NamePath -Path (Join-Path $PSScriptRoot 'R53Upgrade.Data.ps1') -Executable)

$journal = @(Get-NameChildItem (Resolve-NamePath -Path (Join-Path $repo 'Server/Host/Foundation/Migrations')) -Filter '*.sql' | Sort-Object Name | ForEach-Object {
    $sql = [IO.File]::ReadAllText((Resolve-NamePath -Path $_.FullName)).Replace("`r`n","`n")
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

$checkRoot=[IO.Directory]::CreateDirectory((Resolve-NamePath -Path (Join-Path $repo '.artifacts/r59-verification/localplay-contract') -Write)).FullName
$scratch=[IO.Directory]::CreateDirectory((Resolve-NamePath -Path (Join-Path $checkRoot ([guid]::NewGuid().ToString('N'))) -Write)).FullName
$copy=Join-Path $PSScriptRoot 'Copy-R59TrialBackend.ps1'
try {
    & (Resolve-NamePath -Path $copy -Executable) -TrialRoot $scratch
    & (Resolve-NamePath -Path $copy -Executable) -TrialRoot $scratch -VerifyOnly
    $backend=Join-Path $scratch 'backend'
    if (@(Get-ChildItem -Recurse -File -LiteralPath (Resolve-NamePath -Path $backend)).Count -ne 15) {throw 'Unexpected clean backend file count.'}
    $shared=Join-Path $backend 'AstralOath.Shared.dll'
    $release=Join-Path $repo '.artifacts/r59-verification/server-publish'
    foreach ($case in 'extra-local-file','missing-file','changed-shared') {
        switch ($case) {
            'extra-local-file' { [IO.File]::WriteAllText((Resolve-NamePath -Path (Join-Path $backend 'unpublished.local.json') -Write),'{}') }
            'missing-file' { [IO.File]::Move((Resolve-NamePath -Path $shared -Write -Entry),(Resolve-NamePath -Path (Join-Path $scratch 'saved-shared.dll') -Write -Entry)) }
            'changed-shared' { [IO.File]::WriteAllBytes((Resolve-NamePath -Path $shared -Write),[byte[]](1,2,3)) }
        }
        $rejected=$false
        try { & (Resolve-NamePath -Path $copy -Executable) -TrialRoot $scratch -VerifyOnly } catch { $rejected=$true }
        if (!$rejected) { throw "R59 accepted backend fixture $case." }
        switch ($case) {
            'extra-local-file' { [IO.File]::Delete((Resolve-NamePath -Path (Join-Path $backend 'unpublished.local.json') -Write -Entry)) }
            'missing-file' { [IO.File]::Move((Resolve-NamePath -Path (Join-Path $scratch 'saved-shared.dll') -Write -Entry),(Resolve-NamePath -Path $shared -Write -Entry)) }
            'changed-shared' { [IO.File]::Copy((Resolve-NamePath -Path (Join-Path $release 'AstralOath.Shared.dll')),(Resolve-NamePath -Path $shared -Write),$true) }
        }
    }
    & (Resolve-NamePath -Path $copy -Executable) -TrialRoot $scratch -VerifyOnly
} finally {
    if ([IO.Path]::GetDirectoryName($scratch) -ieq $checkRoot -and [IO.Path]::GetFileName($scratch) -cmatch '^[a-f0-9]{32}$') {
        Remove-Item -LiteralPath (Resolve-NamePath -Path $scratch -Write -Entry) -Recurse -Force
    }
}
Write-Output 'R59 clean backend staging and retry passed. Extra, missing and modified files were rejected.'
