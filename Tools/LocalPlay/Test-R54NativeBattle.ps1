#requires -Version 7.4
[CmdletBinding(DefaultParameterSetName='Battle')]
param([Parameter(Mandatory,ParameterSetName='Battle')][ValidateSet('win','loss','opening-loss')][string]$Outcome,
      [Parameter(Mandatory,ParameterSetName='Install')][switch]$InstallOnly,
      [string]$Executable='.artifacts/windows-r52/client/AstralOath.exe',
      [string]$CaptureDirectory, [int]$Width, [int]$Height, [ValidateSet(54,55)][int]$ContentVersion=54)
$ErrorActionPreference='Stop'
$expectedVersion=$ContentVersion
if (!$Width -and !$Height) {
    if ($Outcome -eq 'loss' -or $InstallOnly) { $Width=1920; $Height=1080 }
    else { $Width=2464; $Height=1200 }
}
if ($Width -le 0 -or $Height -le 0) {throw 'Specify both positive dimensions.'}
$repo=(Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$exe=(Resolve-Path -LiteralPath $Executable).Path
$baseline=Get-Content -Raw -LiteralPath (Join-Path (Split-Path $exe) 'player-baseline.json') | ConvertFrom-Json
if ($baseline.appVersion -ne '0.1.28' -or $baseline.baselineId -ne '4bc3fc1a8d35492697d357f385c98e6d') { throw 'Unexpected Windows baseline.' }
$cacheRoot="D:/AstralOathData/windows-native/LocalLow/AstralOath/AstralOath/FoundationContent/$($baseline.baselineId)"
$cachePointer=Join-Path $cacheRoot 'active-release'
$before=(Get-Content -LiteralPath $cachePointer -TotalCount 1).Trim()
$api=if ($ContentVersion -eq 55) {'http://127.0.0.1:7855'} else {'http://127.0.0.1:7853'}
$feed=Invoke-RestMethod -Uri 'http://127.0.0.1:5392/manifest.json' -TimeoutSec 5 -NoProxy
$policy=Invoke-RestMethod -Uri "$api/api/entry/version" -TimeoutSec 5 -NoProxy
if ($feed.version -ne $expectedVersion -or $policy.realmId -ne 'undying-memory' -or $policy.minimumAppVersion -ne $baseline.appVersion) { throw 'Feed or isolated game state does not match the requested content version.' }
if (!$InstallOnly -and $before -ne "$expectedVersion") { throw 'Complete the interactive hot update and exit its process before the battle check.' }
if ($InstallOnly -and $before -eq "$expectedVersion") { throw 'This version is already installed. Use the warm battle check.' }
$mode=if ($InstallOnly) {'install'} else {$Outcome}
if (!$CaptureDirectory) {$CaptureDirectory=Join-Path $repo (".artifacts/arena-r$ContentVersion/native/$mode-"+(Get-Date -Format yyyyMMdd-HHmmss))}
$dest=[IO.Path]::GetFullPath($CaptureDirectory)
if (Test-Path -LiteralPath $dest) { throw "Use a fresh capture directory: $dest" }
[IO.Directory]::CreateDirectory($dest) | Out-Null
$log=Join-Path $dest 'player.log'
$settings=@{ASTRAL_FOUNDATION_URL=$api; NO_PROXY='127.0.0.1,localhost'}
$argsList=@('-popupwindow','-force-d3d11','-screen-fullscreen','0','-screen-width',$Width,'-screen-height',$Height,'-logFile',('"'+$log+'"'))
if (!$InstallOnly) {
    $name=@{win='TowerQAWin';loss='TowerQALoss';'opening-loss'='TowerQAOpeningLoss'}[$Outcome]+$ContentVersion
    $auth=Import-Clixml -LiteralPath (Join-Path $repo ".artifacts/arena-r$ContentVersion/private/$name.clixml")
    $settings.ASTRAL_ARENA_PLAYER_NAME=$name
    $settings.ASTRAL_TOWER_QA_PLAYER_ID=$auth.UserName
    $settings.ASTRAL_TOWER_QA_TOKEN=$auth.GetNetworkCredential().Password
    $settings.ASTRAL_TOWER_BATTLE_OUTCOME=$Outcome
    $settings.ASTRAL_TOWER_BATTLE_CHECK_DIR=$dest
    # On a warm cache the R52 bootstrap can skip the splash for development probes.
    # FoundationEntry prioritizes the R54 tower probe and uses the real game scene.
    $argsList+=@('-astral-arena-battle-smoke','-astral-tower-battle-check')
}
$p=Start-Process $exe -ArgumentList $argsList -WorkingDirectory (Split-Path $exe) -Environment $settings -PassThru -WindowStyle Normal
$receipt=[ordered]@{mode=$mode;pid=$p.Id;startUtc=$p.StartTime.ToUniversalTime().ToString('o');executable=$exe;baselineId=$baseline.baselineId;app=$baseline.appVersion;feed=$feed.version;api=$api;realm=$policy.realmId;cacheBefore=$before;requestedSize=@($Width,$Height)}
$receipt|ConvertTo-Json -Depth 4|Set-Content -LiteralPath (Join-Path $dest 'process.json') -Encoding utf8
Add-Type -Path (Join-Path $PSScriptRoot 'TrialWindow.cs')
$until=[datetime]::UtcNow.AddSeconds(30)
$matched=$false
while (!$p.HasExited -and [datetime]::UtcNow -lt $until) {
    $p.Refresh()
    if ([TrialWindow]::Resize($p.MainWindowHandle,$Width,$Height)) { $matched=$true;break }
    Start-Sleep -Milliseconds 100
}
$receipt.resized=$matched
if (!$p.WaitForExit(360000)) {throw "Timed out waiting for own QA process $($p.Id). Inspect $log"}
$receipt.exitCode=$p.ExitCode
$receipt.cacheAfter=(Get-Content -LiteralPath $cachePointer -TotalCount 1).Trim()
$receipt.finishedUtc=[datetime]::UtcNow.ToString('o')
$patterns=if ($InstallOnly) {@("ASTRAL_CONTENT_RESTART_REQUIRED version=$expectedVersion")} else {@("ASTRAL_CODE_BOOT_OK release=$expectedVersion","ASTRAL_CONTENT_ACTIVE version=$expectedVersion","ASTRAL_TOWER_BATTLE_ENTRY_OK slots=1,3,4","ASTRAL_TOWER_BATTLE_OK $Outcome")}
if ($Outcome -eq 'opening-loss') { $patterns += 'ASTRAL_TOWER_OPENING_PRESENTED skill=true death=true playerCommands=0' }
$receipt.confirmedLogMarkers=@($patterns|Where-Object {Select-String -LiteralPath $log -SimpleMatch $_ -Quiet})
$receipt.passed=$p.ExitCode -eq 0 -and $receipt.cacheAfter -eq "$expectedVersion" -and $receipt.confirmedLogMarkers.Count -eq $patterns.Count
if (!$InstallOnly) {
    $countPattern = if ($Outcome -eq 'opening-loss') {'0'} else {'[1-9][0-9]*'}
    $resultPattern='ASTRAL_TOWER_BATTLE_OK '+[regex]::Escape($Outcome)+' .*manualInputs='+$countPattern+'(?:\s|$)'
    $receipt.passed = $receipt.passed -and (Select-String -LiteralPath $log -Pattern $resultPattern -Quiet)
    $captures = @('01-formation','02-battle',"03-$Outcome",'04-statistics','05-return')
    if ($Outcome -eq 'opening-loss') { $captures += @('02a-opening-action','02b-opening-death') }
    foreach ($capture in $captures) {
        if (!(Test-Path -LiteralPath (Join-Path $dest "$capture.png") -PathType Leaf)) { $receipt.passed=$false }
    }
}
$receipt|ConvertTo-Json -Depth 4|Set-Content -LiteralPath (Join-Path $dest 'receipt.json') -Encoding utf8
if (!$receipt.passed) {throw "Native verification did not pass: $log"}
Write-Output $dest
