#requires -Version 7.4
[CmdletBinding()]param([Parameter(Mandatory)][ValidateSet(55,56,57,58,59)][int]$ContentVersion)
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
$repo=(Resolve-Path -LiteralPath (Resolve-NamePath -Path (Join-Path $PSScriptRoot '../..'))).Path
. (Resolve-NamePath -Path (Join-Path $PSScriptRoot 'LocalUpgrade.Cache.ps1') -Executable)
$pin=Get-Content -LiteralPath (Resolve-NamePath -Path (Join-Path $repo ".artifacts/windows-r$ContentVersion/local/trial-identity.json")) -Raw | ConvertFrom-Json
if ($pin.version -ne $ContentVersion -or $pin.baselineId -cne '4bc3fc1a8d35492697d357f385c98e6d') {throw 'Unexpected trial archive identity.'}
$store=Join-Path 'D:/AstralOathData/windows-native/LocalLow/AstralOath/AstralOath/FoundationContent' $pin.baselineId
$pointer=@(Get-Content -LiteralPath (Resolve-NamePath -Path (Join-Path $store 'active-release')))
if ($pointer.Count -ne 2 -or $pointer[0] -cne [string]$ContentVersion -or $pointer[1] -cne [string]($ContentVersion-1)) {throw 'Native release pointer differs from the expected update.'}
$count=Test-SignedNativeCache (Join-Path $store "releases/$ContentVersion") $pin
$data=[ordered]@{utc=[datetime]::UtcNow;baseline=$pin.baselineId;version=$ContentVersion;previous=$ContentVersion-1;
    verifiedFiles=$count;manifestSha256=$pin.manifestSha256;signatureSha256=$pin.signatureSha256}
$dir=[IO.Directory]::CreateDirectory((Resolve-NamePath -Path (Join-Path $repo ".artifacts/r$ContentVersion-verification") -Write)).FullName
$data | ConvertTo-Json | Tee-Object -FilePath (Join-Path $dir 'native-installed-content.json')
