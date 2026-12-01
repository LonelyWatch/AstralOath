#requires -Version 7.4
[CmdletBinding(DefaultParameterSetName='Battle')]
param([Parameter(Mandatory,ParameterSetName='Battle')][ValidateSet('win','loss','opening-loss')][string]$Outcome,
      [Parameter(Mandatory,ParameterSetName='Install')][switch]$InstallOnly,
      [Parameter(Mandatory,ParameterSetName='Growth')][switch]$Growth,
      [string]$Executable='.artifacts/windows-r52/client/AstralOath.exe',
      [string]$CaptureDirectory, [int]$Width, [int]$Height, [ValidateSet(54,55,56,57,58,59)][int]$ContentVersion=54)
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
$expectedVersion=$ContentVersion
if ($Growth -and $expectedVersion -lt 58) {throw 'The growth foreground probe requires signed content 58 or later.'}
if (!$Width -and !$Height) {
    if ($Outcome -eq 'loss' -or $InstallOnly) { $Width=1920; $Height=1080 }
    else { $Width=2464; $Height=1200 }
}
if ($Width -le 0 -or $Height -le 0) {throw 'Specify both positive dimensions.'}
$repo=(Resolve-Path (Resolve-NamePath -Path (Join-Path $PSScriptRoot '../..'))).Path
$exe=(Resolve-Path -LiteralPath (Resolve-NamePath -Path $Executable)).Path
$baseline=Get-Content -Raw -LiteralPath (Resolve-NamePath -Path (Join-Path (Split-Path $exe) 'player-baseline.json')) | ConvertFrom-Json
if ($baseline.appVersion -ne '0.1.28' -or $baseline.baselineId -ne '4bc3fc1a8d35492697d357f385c98e6d') { throw 'Unexpected Windows baseline.' }
$cacheRoot="D:/AstralOathData/windows-native/LocalLow/AstralOath/AstralOath/FoundationContent/$($baseline.baselineId)"
$cachePointer=Join-Path $cacheRoot 'active-release'
$before=(Get-Content -LiteralPath (Resolve-NamePath -Path $cachePointer) -TotalCount 1).Trim()
$api='http://127.0.0.1:' + @{54=7853;55=7855;56=7866;57=7867;58=7867;59=7868}[$ContentVersion]
$feed=Invoke-RestMethod -Uri 'http://127.0.0.1:5392/manifest.json' -TimeoutSec 5 -NoProxy
$policy=Invoke-RestMethod -Uri "$api/api/entry/version" -TimeoutSec 5 -NoProxy
if ($feed.version -ne $expectedVersion -or $policy.realmId -ne 'undying-memory' -or $policy.minimumAppVersion -ne $baseline.appVersion) { throw 'Feed or isolated game state does not match the requested content version.' }
if (!$InstallOnly -and $before -ne "$expectedVersion") { throw 'Complete the interactive hot update and exit its process before the battle check.' }
if ($InstallOnly -and $before -eq "$expectedVersion") { throw 'This version is already installed. Use the warm battle check.' }
$mode=if ($InstallOnly) {'install'} elseif ($Growth) {'growth'} else {$Outcome}
if (!$CaptureDirectory) {$CaptureDirectory=Join-Path $repo (".artifacts/arena-r$ContentVersion/native/$mode-"+(Get-Date -Format yyyyMMdd-HHmmss))}
$dest=[IO.Path]::GetFullPath($CaptureDirectory)
if (Test-Path -LiteralPath (Resolve-NamePath -Path $dest)) { throw "Use a fresh capture directory: $dest" }
[IO.Directory]::CreateDirectory((Resolve-NamePath -Path $dest -Write)) | Out-Null
$log=Join-Path $dest 'player.log'
$settings=@{ASTRAL_FOUNDATION_URL=$api; NO_PROXY='127.0.0.1,localhost'}
$argsList=@('-popupwindow','-force-d3d11','-screen-fullscreen','0','-screen-width',$Width,'-screen-height',$Height,'-logFile',('"'+$log+'"'))
if ($Growth) {
    $settings.ASTRAL_ARENA_PLAYER_NAME='GrowthQA'+[guid]::NewGuid().ToString('N').Substring(0,6)
    $settings.ASTRAL_EQUIPMENT_CAPTURE_DIR=$dest
    $argsList+=@('-astral-arena-battle-smoke','-astral-equipment-smoke','-astral-growth-smoke')
} elseif (!$InstallOnly) {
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
$receipt|ConvertTo-Json -Depth 4|Set-Content -LiteralPath (Resolve-NamePath -Path (Join-Path $dest 'process.json') -Write) -Encoding utf8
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
$receipt.cacheAfter=(Get-Content -LiteralPath (Resolve-NamePath -Path $cachePointer) -TotalCount 1).Trim()
$receipt.finishedUtc=[datetime]::UtcNow.ToString('o')
$patterns=if ($InstallOnly) {@("ASTRAL_CONTENT_RESTART_REQUIRED version=$expectedVersion")} else {@("ASTRAL_CODE_BOOT_OK release=$expectedVersion","ASTRAL_CONTENT_ACTIVE version=$expectedVersion")}
if ($Growth) {$patterns+=,'ASTRAL_GROWTH_PLAYER_OK flower=true ascend=true awaken=true foreground=true restored=true'}
if ($Outcome) {$patterns+=@('ASTRAL_TOWER_BATTLE_ENTRY_OK slots=1,3,4',"ASTRAL_TOWER_BATTLE_OK $Outcome")}
if ($Outcome -eq 'opening-loss') { $patterns += 'ASTRAL_TOWER_OPENING_PRESENTED skill=true death=true playerCommands=0' }
$receipt.confirmedLogMarkers=@($patterns|Where-Object {Select-String -LiteralPath $log -SimpleMatch $_ -Quiet})
$receipt.passed=$p.ExitCode -eq 0 -and $receipt.cacheAfter -eq "$expectedVersion" -and $receipt.confirmedLogMarkers.Count -eq $patterns.Count
if ($Growth) {
    $captures=@('hero-overview','penguin-preview','penguin-result','flower-preview','ascend-selection','awaken-selection')
    foreach($effect in 'flower','ascend','awaken') {
        $captures+=@("$effect-result","$effect-return")
        $captures+=@(240,366,489,777|ForEach-Object {"$effect-light-$_"})
    }
    foreach($capture in $captures) {
        if (!(Test-Path -LiteralPath (Resolve-NamePath -Path (Join-Path $dest "$capture.png")) -PathType Leaf)) {$receipt.passed=$false}
    }
} elseif (!$InstallOnly) {
    $countPattern = if ($Outcome -eq 'opening-loss') {'0'} else {'[1-9][0-9]*'}
    $resultPattern='ASTRAL_TOWER_BATTLE_OK '+[regex]::Escape($Outcome)+' .*manualInputs='+$countPattern+'(?:\s|$)'
    $receipt.passed = $receipt.passed -and (Select-String -LiteralPath $log -Pattern $resultPattern -Quiet)
    $captures = @('01-formation','02-battle',"03-$Outcome",'04-statistics','05-return')
    if ($expectedVersion -ge 58) { $captures += @('04a-statistics-amounts','04b-statistics-support') }
    if ($Outcome -eq 'opening-loss') { $captures += @('02a-opening-action','02b-opening-death') }
    foreach ($capture in $captures) {
        if (!(Test-Path -LiteralPath (Resolve-NamePath -Path (Join-Path $dest "$capture.png")) -PathType Leaf)) { $receipt.passed=$false }
    }
}
$receipt|ConvertTo-Json -Depth 4|Set-Content -LiteralPath (Resolve-NamePath -Path (Join-Path $dest 'receipt.json') -Write) -Encoding utf8
if (!$receipt.passed) {throw "Native verification did not pass: $log"}
Write-Output $dest
