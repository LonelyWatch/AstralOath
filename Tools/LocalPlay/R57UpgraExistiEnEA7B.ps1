#requires -Version 7.4
[CmdletBinding()]param(
    [switch]$ServicesOnly,
    [switch]$VerifyOnly,
    [string]$Repository = 'D:\UnityProjects\AstralOath',
    [string]$TrialRoot
)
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

$next = Join-Path $Repository '.artifacts/windows-r57'
& (Resolve-NamePath -Path (Join-Path $next 'local/Start-R57IsolatedTrial.ps1') -Executable) -Repository $Repository -TrialRoot $next -ServicesOnly:$ServicesOnly -VerifyOnly:$VerifyOnly
