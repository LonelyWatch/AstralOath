#requires -Version 7.4
# Source filename is short; copied bytes replace only the stable external R52 local entry.
[CmdletBinding()]
param([switch]$ServicesOnly,[switch]$VerifyOnly,[string]$Repository='D:\UnityProjects\AstralOath',[string]$TrialRoot)
$ErrorActionPreference='Stop'
# The legacy .cmd passes its own R52 TrialRoot. It is deliberately not the R60 target.
$next=Join-Path $Repository '.artifacts/windows-r60'
& (Join-Path $next 'local/Start-R60IsolatedTrial.ps1') -Repository $Repository -TrialRoot $next -ServicesOnly:$ServicesOnly -VerifyOnly:$VerifyOnly
