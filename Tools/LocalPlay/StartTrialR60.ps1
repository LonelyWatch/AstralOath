#requires -Version 7.4
[CmdletBinding()]
param([string]$Repository='D:\UnityProjects\AstralOath',[string]$TrialRoot,
    [switch]$ValidateOnly,[switch]$VerifyOnly,[switch]$ServicesOnly)
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'TrialCoreR60.ps1')
$repo=(Resolve-Path -LiteralPath $Repository).Path
. (Get-R60NameHelper $repo)
. (Resolve-NamePath -Path (Join-Path $repo 'Tools/ProjectEnvironment.ps1'))
Initialize-AstralProjectEnvironment -RepositoryRoot $repo | Out-Null
. (Resolve-NamePath -Path (Join-Path $repo 'Tools/LocalPlay/LocalUpgrade.Process.ps1'))
$modes=@($ValidateOnly,$VerifyOnly,$ServicesOnly)
if(@($modes | Where-Object {$_}).Count -gt 1){throw 'Choose only one startup mode.'}
if(!$TrialRoot){$TrialRoot=Join-Path $repo '.artifacts/windows-r60'}
$trial=(Resolve-Path -LiteralPath $TrialRoot).Path
$pin=Assert-R60Package $trial $repo
if($ValidateOnly){Write-Output 'R60 / app0.2.0 format4 inventory, mother/current content, signed payload and real old-DLL/schema38 compatibility proof verified; live schema/services not checked.';return}
$mutex=[Threading.Mutex]::new($false,'Local\AstralOath-IsolatedTrial-7852-5392');$held=$false
try {
    try{$held=$mutex.WaitOne(30000)}catch [Threading.AbandonedMutexException]{$held=$true}
    if(!$held){throw 'Another trial launcher owns the cutover lock.'}
    if($VerifyOnly){$null=Test-R60Online $trial $pin $repo;Write-Output 'R60 files, pinned live services/configuration AND exact schema38 journal verified.';return}
    $null=Start-R60Services $trial $pin $repo
    if($ServicesOnly){return}
    $client=Join-Path $trial 'client/AstralOath.exe'
    $process=Start-Process -FilePath $client -WorkingDirectory (Split-Path $client) -Environment @{ASTRAL_FOUNDATION_URL=$pin.gameUrl;NO_PROXY='127.0.0.1,localhost'} -PassThru
    Write-R60Json (Join-Path $trial 'local/runtime/last-client.json') @{pid=$process.Id;startUtcTicks=[string]$process.StartTime.ToUniversalTime().Ticks;path=$client;baselineId=$pin.baselineId;contentVersion=60}
} finally {if($held){$mutex.ReleaseMutex()};$mutex.Dispose()}
