#requires -Version 7.4
param([switch]$VerifyOnly)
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
    if($cmd -match ([regex]::Escape($expectedDll)+'"?\s*$')){ & (Resolve-NamePath -Path $launcher -Executable) -BackendDirectory $new -VerifyOnly; return }
    if($VerifyOnly){throw 'The new QA server is not running.'}
    $oldDll=Join-Path $old 'AstralOath.Server.dll'
    if($cmd -notmatch ([regex]::Escape($oldDll)+'"?\s*$')){throw 'Unexpected existing QA server path.'}
    & (Resolve-NamePath -Path $launcher -Executable) -BackendDirectory $old -VerifyOnly
    $proc.Kill()
    if(!$proc.WaitForExit(12000)){throw 'Previous QA server is still running.'}
} elseif($VerifyOnly){throw 'QA server is not running.'}
try{& (Resolve-NamePath -Path $launcher -Executable) -BackendDirectory $new; & (Resolve-NamePath -Path $launcher -Executable) -BackendDirectory $new -VerifyOnly}
catch {& (Resolve-NamePath -Path $launcher -Executable) -BackendDirectory $old;throw}
