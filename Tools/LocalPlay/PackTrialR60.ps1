#requires -Version 7.4
# R60 new-mother packaging; see R60Trial.md for evidence and execution boundaries.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet('Prepare','Verify','Archive')][string]$Action,
    [Parameter(Mandatory)][string]$Repository,
    [Parameter(Mandatory)][string]$BuildRoot,
    [Parameter(Mandatory)][string]$SignedRelease,
    [Parameter(Mandatory)][string]$BackendPublish,
    [Parameter(Mandatory)][ValidatePattern('^[0-9a-f]{32}$')][string]$BaselineId,
    [string]$TrialRoot,[string]$ArchivePath
)
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'TrialCoreR60.ps1')
$repo=(Resolve-Path -LiteralPath $Repository).Path
. (Get-R60NameHelper $repo)
. (Resolve-NamePath -Path (Join-Path $repo 'Tools/ProjectEnvironment.ps1'))
Initialize-AstralProjectEnvironment -RepositoryRoot $repo | Out-Null
if(!$TrialRoot){$TrialRoot=Join-Path $repo '.artifacts/windows-r60'}
$trial=Assert-R60Artifacts $repo $TrialRoot
$build=(Resolve-Path -LiteralPath $BuildRoot).Path
$signed=(Resolve-Path -LiteralPath $SignedRelease).Path
$publish=(Resolve-Path -LiteralPath $BackendPublish).Path
foreach($sourceRoot in @($build,$signed,$publish)){Assert-R60NoReparse $sourceRoot}
if((Split-Path -Leaf $build) -cnotmatch '^player-v60-([0-9a-f]{32})$'){throw 'Use the actual completed full-player v60 build directory, not a hot build or R52 client.'}
$buildId=$Matches[1]
$package=Read-R60Json (Join-Path $build 'package.complete.json')
$archive=Read-R60Json (Join-Path $build 'baseline.complete.json')
$baseline=Read-R60Json (Join-Path $build 'player-baseline.json')
$old=Read-R60Json (Join-Path $repo '.artifacts/windows-r59/local/trial-identity.json')
if($package.packageName -cne 'Foundation' -or $package.contentVersion -ne 60 -or $package.baselineId -cne $BaselineId -or
   $package.packageDirectory -cne 'bundles/StandaloneWindows64/Foundation/foundation-60' -or
   $archive.packageName -cne 'Foundation' -or $archive.variant -cne 'Win64' -or !$archive.development -or $archive.contentVersion -ne 60 -or
   $archive.player.baselineId -cne $BaselineId -or $archive.player.appVersion -cne $baseline.appVersion -or
   $archive.player.platform -cne $baseline.platform -or $archive.player.architecture -cne $baseline.architecture -or
   $archive.player.requiresDownloadedContent -ne $baseline.requiresDownloadedContent -or $archive.player.contentVersion -ne $baseline.contentVersion -or
   $baseline.baselineId -cne $BaselineId -or $old.baselineId -ceq $BaselineId -or
   $baseline.appVersion -cne '0.1.29' -or $baseline.platform -cne 'StandaloneWindows64' -or $baseline.architecture -cne 'x64' -or
   !$baseline.requiresDownloadedContent -or $baseline.contentVersion -ne 0 -or $old.version -ne 59){throw 'New mother, completed receipts, platform or source R59 identity mismatch.'}

$snapshot=Join-Path $build 'sources/Assets/Game/HotUpdate/Generated'
$code=Read-R60Json (Join-Path $snapshot 'manifest.json')
if($code.baselineId -cne $BaselineId -or $code.platform -cne $baseline.platform -or $code.architecture -cne $baseline.architecture -or
   $code.entryAssembly -cne $package.entryAssembly -or $code.entryType -cne $package.entryType){throw 'Code snapshot belongs to another baseline or entry.'}
foreach($kind in @('hot','aot')) {
    $rows=if($kind -ceq 'hot'){@($code.assemblies)}else{@($code.aotMetadata)}
    foreach($row in $rows) {
        if($row.name -cnotmatch '^[A-Za-z0-9_.-]+$' -or $row.sha256 -cnotmatch '^[0-9a-f]{64}$'){throw 'Invalid code archive member.'}
        $file=Join-Path $snapshot ($kind+'/'+$row.name+'.bytes')
        if((Get-Item -LiteralPath $file).Length -ne $row.size -or (Get-R60Hash $file) -cne $row.sha256){throw 'Code source snapshot hash mismatch.'}
    }
}
foreach($row in @($archive.strippedAssemblies)+@($archive.metadataAssemblies)) {
    if($row.name -cnotmatch '^[A-Za-z0-9_.-]+$'){throw 'Invalid AOT archive member.'}
    $file=Join-Path $build ('stripped-aot/'+$row.name+'.dll')
    if((Get-Item -LiteralPath $file).Length -ne $row.size -or (Get-R60Hash $file) -cne $row.sha256){throw 'New mother stripped-AOT archive mismatch.'}
}
$manifest=Assert-R60Release $signed $build
$sourcePackage=Join-Path $build $package.packageDirectory
foreach($row in $manifest.files) {
    $leaf=$row.path.Substring('yooasset/Foundation/'.Length)
    $source=Join-Path $sourcePackage $leaf
    if((Get-Item -LiteralPath $source).Length -ne $row.size -or (Get-R60Hash $source) -cne $row.sha256){throw 'Signed resource differs from the same completed v60 build.'}
}

$runtimeNames=@('AstralOath.exe','GameAssembly.dll','UnityCrashHandler64.exe','UnityPlayer.dll','baselib.dll','player-baseline.json','AstralOath_Data')
if(Test-Path -LiteralPath (Join-Path $build 'WinPixEventRuntime.dll')){$runtimeNames+='WinPixEventRuntime.dll'}
foreach($top in Get-ChildItem -LiteralPath $build -Force) {
    $nonShipping=if($top.PSIsContainer){$top.Name -cin @('bundles','sources','stripped-aot','embedded') -or $top.Name.EndsWith('_BackUpThisFolder_ButDontShipItWithYourGame',[StringComparison]::Ordinal)}else{$top.Name -cin @('package.complete.json','baseline.complete.json') -or $top.Extension -ceq '.pdb'}
    if($top.Name -cnotin $runtimeNames -and !$nonShipping){throw "Unclassified new mother root member: $($top.Name). Review the runtime layout before packing."}
}
$clientRows=@(foreach($required in $runtimeNames) {
    $item=Get-Item -LiteralPath (Join-Path $build $required) -ErrorAction Stop
    if($item.PSIsContainer) {
        foreach($row in Get-R60Tree $item.FullName){[pscustomobject]@{path=$required+'/'+$row.path;size=$row.size;sha256=$row.sha256}}
    } else {[pscustomobject]@{path=$required;size=$item.Length;sha256=Get-R60Hash $item.FullName}}
})
if(Test-Path -LiteralPath (Join-Path $build 'AstralOath_Data/StreamingAssets/yoo/Foundation')){throw 'Minimum player unexpectedly contains Foundation business payload.'}
$publishRows=@(Get-R60Tree $publish | Where-Object {$_.path -cnotmatch '^[^/]+\.pdb$'})
$rootAllowed=@('AstralOath.Server.exe','AstralOath.Server.dll','AstralOath.Server.deps.json','AstralOath.Server.runtimeconfig.json','AstralOath.Server.staticwebassets.endpoints.json',
    'AstralOath.Shared.dll','AstralOath.Battle.dll','Google.Protobuf.dll','Microsoft.Extensions.Hosting.WindowsServices.dll','MySqlConnector.dll','System.ServiceProcess.ServiceController.dll','web.config')
foreach($row in $publishRows) {
    if($row.path -cnotin $rootAllowed -and $row.path -cnotmatch '^(Inventory/TrainingEquipment\.json|Summon/SummonBanners\.json|runtimes/win/lib/net10\.0/System\.ServiceProcess\.ServiceController\.dll)$') {throw "Unclassified clean backend publish member: $($row.path)"}
}
foreach($name in ($rootAllowed+@('Inventory/TrainingEquipment.json','Summon/SummonBanners.json','runtimes/win/lib/net10.0/System.ServiceProcess.ServiceController.dll'))){if($name -cnotin $publishRows.path){throw "Clean publish missing $name"}}

if($Action -eq 'Prepare') {
    if(Test-Path -LiteralPath $trial){throw 'Refuse to overwrite a prepared or historical trial.'}
    $stage=$trial+'.Preparing'+[guid]::NewGuid().ToString('N')
    Assert-R60NoReparse $stage
    [void][IO.Directory]::CreateDirectory($stage)
    # On failure retain this uniquely named stage for inspection; never delete an unchecked tree.
    Copy-R60Files $build (Join-Path $stage 'client') $clientRows
    Copy-R60Files $publish (Join-Path $stage 'backend') $publishRows
    $releaseRows=@(@{path='manifest.json';size=(Get-Item (Join-Path $signed 'manifest.json')).Length;sha256=Get-R60Hash (Join-Path $signed 'manifest.json')},
        @{path='manifest.sig';size=(Get-Item (Join-Path $signed 'manifest.sig')).Length;sha256=Get-R60Hash (Join-Path $signed 'manifest.sig')})+@($manifest.files)
    Copy-R60Files $signed (Join-Path $stage 'release') $releaseRows
    [void][IO.Directory]::CreateDirectory((Join-Path $stage 'local/proofs'))
    foreach($name in @('baseline.complete.json','package.complete.json')){[IO.File]::Copy((Join-Path $build $name),(Join-Path $stage ('local/proofs/'+$name)))}
    [IO.File]::Copy((Join-Path $snapshot 'manifest.json'),(Join-Path $stage 'local/proofs/code-manifest.json'))
    foreach($pair in @(@('TrialCoreR60.ps1','TrialCoreR60.ps1'),@('StartTrialR60.ps1','Start-R60IsolatedTrial.ps1'),@('EntryTrialR60.ps1','EntryTrialR60.ps1'))) {
        [IO.File]::Copy((Join-Path $PSScriptRoot $pair[0]),(Join-Path $stage ('local/'+$pair[1])))
    }
    $cmd=@'
@echo off
setlocal
if not defined ASTRAL_OATH_WORKSPACE set "ASTRAL_OATH_WORKSPACE=D:\UnityProjects\AstralOath"
"%ASTRAL_OATH_WORKSPACE%\.tools\powershell\pwsh.exe" -NoLogo -NoProfile -ExecutionPolicy Bypass -File "%~dp0local\Start-R60IsolatedTrial.ps1" -Repository "%ASTRAL_OATH_WORKSPACE%" -TrialRoot "%~dp0." %*
if errorlevel 1 (
  echo R60 could not start. Inspect the explicit error and local/runtime logs.
  if "%~1"=="" pause
  exit /b 1
)
exit /b 0
'@
    [IO.File]::WriteAllText((Join-Path $stage '独立试玩.cmd'),$cmd,[Text.UTF8Encoding]::new($false))
    [IO.File]::WriteAllText((Join-Path $stage 'local/试玩说明.md'),"R60 / 0.1.29; baseline $BaselineId; build $buildId.`nUse the existing main player database via 7852 and signed feed 5392. Workspace toolchain/R38 existing-engine helpers are prerequisites. No database is included in this archive.`n",[Text.UTF8Encoding]::new($false))
    $dependencies=@(foreach($logical in @('Tools/Naming/NonCsRewrite.ps1','Tools/ProjectEnvironment.ps1','Tools/LocalPlay/LocalUpgrade.Process.ps1','Tools/LocalPlay/R53Upgrade.Data.ps1','Tools/LocalPlay/MySqlProcessIdentity.ps1',
        '.artifacts/windows-r38/server/Cutover.Common.ps1','.artifacts/windows-r38/server/Runtime.Common.ps1','.artifacts/windows-r38/server/DetachedHostLauncher.cs','.artifacts/windows-r38/server/cutover-manifest.json','.artifacts/windows-r38/server/development.json',
        '.tools/dotnet/dotnet.exe','.tools/python/cpython-3.12.12-windows-x86_64-none/python.exe')) {
        $physical=Resolve-NamePath -Path (Join-Path $repo $logical)
        @{path=$logical;sha256=Get-R60Hash $physical}
    })
    $pin=[ordered]@{formatVersion=2;version=60;appVersion='0.1.29';baselineId=$BaselineId;buildId=$buildId;realmId='undying-memory';gameUrl='http://127.0.0.1:7852';feedUrl='http://127.0.0.1:5392';
        backendSha256=Get-R60Hash (Join-Path $stage 'backend/AstralOath.Server.dll');sharedSha256=Get-R60Hash (Join-Path $stage 'backend/AstralOath.Shared.dll');battleSha256=Get-R60Hash (Join-Path $stage 'backend/AstralOath.Battle.dll');
        manifestSha256=Get-R60Hash (Join-Path $stage 'release/manifest.json');signatureSha256=Get-R60Hash (Join-Path $stage 'release/manifest.sig');dependencies=$dependencies;files=@(Get-R60Tree $stage)}
    $pin | ConvertTo-Json -Depth 100 | Set-Content -LiteralPath (Join-Path $stage 'local/trial-identity.json') -Encoding utf8
    $null=Assert-R60Package $stage $repo
    [IO.Directory]::Move($stage,$trial)
}
$pin=Assert-R60Package $trial $repo
if($pin.baselineId -cne $BaselineId -or $pin.buildId -cne $buildId){throw 'Prepared package differs from the specified build.'}
if($Action -eq 'Archive') {
    if(!$ArchivePath){$ArchivePath=Join-Path $repo '.artifacts/AstralOath-R60-Windows.zip'}
    $zip=Assert-R60Artifacts $repo $ArchivePath
    if(Test-Path -LiteralPath $zip){throw 'Never overwrite an existing archive.'}
    $rows=@($pin.files)+@(@{path='local/trial-identity.json';size=(Get-Item (Join-Path $trial 'local/trial-identity.json')).Length;sha256=Get-R60Hash (Join-Path $trial 'local/trial-identity.json')})
    $partial=$zip+'.'+[guid]::NewGuid().ToString('N')+'.partial'
    Assert-R60NoReparse $partial
    $writer=[IO.Compression.ZipFile]::Open($partial,[IO.Compression.ZipArchiveMode]::Create)
    try {foreach($row in $rows){$level=if($row.path.EndsWith('.bundle',[StringComparison]::Ordinal)){[IO.Compression.CompressionLevel]::NoCompression}else{[IO.Compression.CompressionLevel]::Fastest};$null=[IO.Compression.ZipFileExtensions]::CreateEntryFromFile($writer,(Join-R60Path $trial $row.path),$row.path,$level)}} finally {$writer.Dispose()}
    $reader=[IO.Compression.ZipFile]::OpenRead($partial)
    try {
        if($reader.Entries.Count -ne $rows.Count){throw 'Archive entry count differs.'}
        foreach($row in $rows){$item=$reader.GetEntry($row.path);if(!$item -or $item.Length -ne $row.size){throw 'Archive length differs.'};$stream=$item.Open();try{$hash=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream)).ToLowerInvariant()}finally{$stream.Dispose()};if($hash -cne $row.sha256){throw 'Archive bytes differ.'}}
    } finally {$reader.Dispose()}
    [IO.File]::Move($partial,$zip)
    "$(Get-R60Hash $zip)  $([IO.Path]::GetFileName($zip))" | Set-Content -LiteralPath ($zip+'.sha256') -Encoding ascii
}
Write-Output "R60 $Action verified; baseline=$($pin.baselineId), build=$($pin.buildId). No service or DB switch was performed."
