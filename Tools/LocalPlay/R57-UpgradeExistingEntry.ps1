#requires -Version 7.4
[CmdletBinding()]param(
    [switch]$ServicesOnly,
    [switch]$VerifyOnly,
    [string]$Repository = 'D:\UnityProjects\AstralOath',
    [string]$TrialRoot
)
$next = Join-Path $Repository '.artifacts/windows-r57'
& (Join-Path $next 'local/Start-R57IsolatedTrial.ps1') -Repository $Repository -TrialRoot $next -ServicesOnly:$ServicesOnly -VerifyOnly:$VerifyOnly
