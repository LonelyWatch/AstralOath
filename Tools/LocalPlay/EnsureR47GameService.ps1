#requires -Version 7.0
[CmdletBinding()]
param([switch]$VerifyOnly,[switch]$SwitchToR47,[switch]$Execute,[string]$PreflightReceipt,
      [string]$ResultId=([Guid]::NewGuid().ToString('N')))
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
. (Resolve-NamePath -Path (Join-Path $PSScriptRoot 'R44Service.Identity.ps1') -Executable)
. (Resolve-NamePath -Path (Join-Path $PSScriptRoot 'R44Service.Common.ps1') -Executable)
. (Resolve-NamePath -Path (Join-Path $PSScriptRoot 'R47Service.Identity.ps1') -Executable)
. (Resolve-NamePath -Path (Join-Path $PSScriptRoot 'R47Service.Common.ps1') -Executable)
if($MyInvocation.InvocationName -ne '.'){
    Invoke-R47GameService -VerifyOnly:$VerifyOnly -SwitchToR47:$SwitchToR47 -Execute:$Execute -PreflightReceipt $PreflightReceipt -ResultId $ResultId|ConvertTo-Json -Depth 14 -Compress
}
