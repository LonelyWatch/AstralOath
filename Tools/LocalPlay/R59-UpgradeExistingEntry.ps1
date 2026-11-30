#requires -Version 7.4
[CmdletBinding()]param(
    [switch]$ServicesOnly,
    [switch]$VerifyOnly,
    [string]$Repository = 'D:\UnityProjects\AstralOath',
    [string]$TrialRoot
)
$next = Join-Path $Repository '.artifacts/windows-r59'
& (Join-Path $next 'local/Start-R59IsolatedTrial.ps1') -Repository $Repository -TrialRoot $next -ServicesOnly:$ServicesOnly -VerifyOnly:$VerifyOnly
