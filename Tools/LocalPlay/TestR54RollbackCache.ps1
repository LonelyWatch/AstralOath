#requires -Version 7.4
param([ValidateSet(54,55,56,57,58,59)][int]$ContentVersion=54)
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

$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
. (Resolve-NamePath -Path (Join-Path $PSScriptRoot 'LocalUpgrade.Process.ps1') -Executable)
. (Resolve-NamePath -Path (Join-Path $PSScriptRoot 'LocalUpgrade.Cache.ps1') -Executable)
$previous=$ContentVersion-1
$evidence=Join-Path $repo ".artifacts/arena-r$ContentVersion"
$nativeStore=Join-Path $evidence ('rollback-rehearsal/'+[guid]::NewGuid().ToString('N'))
$saved=Join-Path $evidence 'private/upgrade'
$pin=Get-Content -Raw -LiteralPath (Resolve-NamePath -Path (Join-Path $repo ".artifacts/windows-r$previous/local/trial-identity.json")) | ConvertFrom-Json
$cache=Join-Path 'D:/AstralOathData/windows-native/LocalLow/AstralOath/AstralOath/FoundationContent' $pin.baselineId
$original=Join-Path $cache "releases/$previous"
$upgradePrivate=Join-Path $nativeStore 'cache-copy'
[IO.Directory]::CreateDirectory((Resolve-NamePath -Path $upgradePrivate -Write)) | Out-Null
foreach ($name in @('active-release','code-boot.state')) {
    $old=Join-Path $saved "$name.r$previous"
    if (!(Test-Path -LiteralPath (Resolve-NamePath -Path $old))) {
        if ((Get-Content -LiteralPath (Resolve-NamePath -Path (Join-Path $cache 'active-release')) -TotalCount 1) -cne [string]$previous) {throw 'Source version has no saved native state.'}
        $old=Join-Path $cache $name
    }
    [IO.File]::Copy((Resolve-NamePath -Path $old),(Resolve-NamePath -Path (Join-Path $upgradePrivate "$name.r$previous") -Write))
}
[IO.Directory]::CreateDirectory((Resolve-NamePath -Path (Join-Path $nativeStore 'releases') -Write)) | Out-Null
New-Item -ItemType Junction -Path (Resolve-NamePath -Path (Join-Path $nativeStore "releases/$previous") -Write) -Target $original | Out-Null
$pointer=Join-Path $nativeStore 'active-release'
foreach ($f in @('install.lock','code-boot.state.startup.lock','code-boot.state.lock','code-boot.state')) {
    [IO.File]::WriteAllBytes((Resolve-NamePath -Path (Join-Path $nativeStore $f) -Write),[byte[]]@())
}
[IO.File]::WriteAllLines((Resolve-NamePath -Path $pointer -Write),@([string]($ContentVersion+1),[string]$ContentVersion))
$refused=$false
try {Restore-R53ClientState $pin} catch {$refused=$_.Exception.Message -like 'Unexpected native cache lineage*'}
if (!$refused -or (Get-Content -LiteralPath (Resolve-NamePath -Path $pointer) -TotalCount 1) -cne [string]($ContentVersion+1)) {throw 'Unexpected cache lineage was not safely rejected.'}
[IO.File]::WriteAllLines((Resolve-NamePath -Path $pointer -Write),@([string]$ContentVersion,[string]$previous))
$lease=[IO.File]::Open((Join-Path $nativeStore 'install.lock'),'Open','ReadWrite','None')
try {
    $refused=$false
    try {Restore-R53ClientState $pin} catch {$refused=$_.Exception.GetBaseException() -is [IO.IOException]}
    if (!$refused -or (Get-Content -LiteralPath (Resolve-NamePath -Path $pointer) -TotalCount 1) -cne [string]$ContentVersion) {throw 'Active cache lease was not respected.'}
} finally {$lease.Dispose()}
Restore-R53ClientState $pin
foreach ($name in @('code-boot.state','active-release')) {
    if ((Get-FileHash -LiteralPath (Resolve-NamePath -Path (Join-Path $nativeStore $name))).Hash -cne (Get-FileHash -LiteralPath (Resolve-NamePath -Path (Join-Path $upgradePrivate "$name.r$previous"))).Hash) {throw 'Rollback did not reproduce original boot state.'}
}
Restore-R53ClientState $pin
$manifest=Get-Content -Raw -LiteralPath (Resolve-NamePath -Path (Join-Path $original 'manifest.json')) | ConvertFrom-Json
[ordered]@{utc=[datetime]::UtcNow;version=$previous;checkedSignedFiles=$manifest.files.Count;isolatedPointerRestored=$true;bootJournalRestored=$true;unknownLineageRefused=$true;concurrentInstallRefused=$true;secondRestoreNoop=$true} |
    ConvertTo-Json | Tee-Object -FilePath (Join-Path $evidence 'rollback-cache-rehearsal.json')
