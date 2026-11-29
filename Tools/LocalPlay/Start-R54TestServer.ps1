#requires -Version 7.4
param([switch]$VerifyOnly)
$ErrorActionPreference='Stop'
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$new=Join-Path $repo '.artifacts/windows-r54/backend'
$old=Join-Path $repo '.artifacts/windows-r53/backend'
$launcher=Join-Path $PSScriptRoot 'Start-R53GameServer.ps1'
$listeners=@(Get-NetTCPConnection -State Listen -LocalPort 7853 -ErrorAction SilentlyContinue)
if($listeners.Count -gt 0){
    if($listeners.Count -ne 1 -or $listeners[0].LocalAddress -cne '127.0.0.1'){throw 'Unexpected QA listener.'}
    $proc=Get-Process -Id $listeners[0].OwningProcess
    $cmd=(Get-CimInstance Win32_Process -Filter "ProcessId=$($proc.Id)").CommandLine
    $expectedDll=Join-Path $new 'AstralOath.Server.dll'
    if($cmd -match ([regex]::Escape($expectedDll)+'"?\s*$')){ & $launcher -BackendDirectory $new -VerifyOnly; return }
    if($VerifyOnly){throw 'The new QA server is not running.'}
    $oldDll=Join-Path $old 'AstralOath.Server.dll'
    if($cmd -notmatch ([regex]::Escape($oldDll)+'"?\s*$')){throw 'Unexpected existing QA server path.'}
    & $launcher -BackendDirectory $old -VerifyOnly
    $proc.Kill()
    if(!$proc.WaitForExit(12000)){throw 'Previous QA server is still running.'}
} elseif($VerifyOnly){throw 'QA server is not running.'}
try{& $launcher -BackendDirectory $new; & $launcher -BackendDirectory $new -VerifyOnly}
catch {& $launcher -BackendDirectory $old;throw}
