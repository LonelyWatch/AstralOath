#requires -Version 7.4
# No real process, socket, network, ACL or DB operations. Real draft control flow
# runs against an artifact-only fake repository and explicit boundary substitutes.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Receipt)
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
$suiteRoot=$PSScriptRoot
$fixtureRoot=Join-Path ([IO.Path]::GetFullPath((Join-Path $suiteRoot '../..'))) ('.artifacts/r60-fixtures/Run'+[guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($fixtureRoot)
$results=[Collections.Generic.List[object]]::new()
function Assert-Case([bool]$Condition,[string]$Message){if(!$Condition){throw $Message}}
function Get-ErrorText($Failure){if(!$Failure){return ''};$exception=if($Failure -is [Management.Automation.ErrorRecord]){$Failure.Exception}else{$Failure};if($exception -is [AggregateException]){return ($exception.Flatten().InnerExceptions.Message -join ' | ')};$exception.Message}
function Invoke-Case([string]$Name,[scriptblock]$Body){try{& $Body;$results.Add([pscustomobject]@{name=$Name;passed=$true;error=$null})}catch{$results.Add([pscustomobject]@{name=$Name;passed=$false;error=Get-ErrorText $_})}}
function New-CaseRoot([string]$Name){$path=Join-Path $fixtureRoot $Name;[void][IO.Directory]::CreateDirectory($path);$path}
function Write-CaseFile([string]$Root,[string]$Relative,[string]$Text){$path=Join-Path $Root $Relative;[void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($path));[IO.File]::WriteAllText($path,$Text,[Text.UTF8Encoding]::new($false));$path}
function New-FakeProcess([int]$Number,[string]$Executable,[long]$Ticks=639002304000000000){
    $value=[pscustomobject]@{Id=$Number;Path=$Executable;StartTime=[datetime]::new($Ticks,[DateTimeKind]::Utc);HasExited=$false;Killed=$false;Waited=$false;Disposed=$false;CommandLine=''}
    $value|Add-Member ScriptMethod Refresh {}
    $value|Add-Member ScriptMethod Kill {$this.Killed=$true;$this.HasExited=$true;if($this.PSObject.Properties['Port']){if($global:R60Switch.Ports[$this.Port] -ceq $this.OwnerRoot){$global:R60Switch.Ports[$this.Port]=''}}}
    $value|Add-Member ScriptMethod WaitForExit {param($Milliseconds);$this.Waited=$true;return $true}
    $value|Add-Member ScriptMethod Dispose {$this.Disposed=$true}
    $value
}

. (Join-Path $suiteRoot 'TrialCoreR60.ps1')
# These functions deliberately shadow all native boundaries the startup path can use.
function Start-Process {param($FilePath,$ArgumentList,$WorkingDirectory,$Environment,$WindowStyle,[switch]$PassThru,$RedirectStandardOutput,$RedirectStandardError)
    if($FilePath.EndsWith('dotnet.exe') -and (!$Environment.ConnectionStrings__MySql -or $Environment.ConnectionStrings__MySql -notmatch 'Database=astraloath_uid_20261128')){throw 'fixture valid database connection was lost at the environment boundary'}
    $global:R60Case.Starts++
    $number=if($FilePath.EndsWith('python.exe')){72}else{71}
    $process=New-FakeProcess $number $FilePath
    $process.CommandLine='"'+$FilePath+'" '+(@($ArgumentList)-join ' ')
    $global:R60Case.Created.Add($process)
    $global:R60Case.Lookup[$number]=$process
    if($global:R60Case.Scenario -eq 'StartupSuccess'){$global:R60Case.Listeners[$(if($number -eq 71){7852}else{5392})]=$number}
    if($global:R60Case.Scenario -eq 'ReuseTicks'){$global:R60Case.Lookup[$number]=New-FakeProcess $number $FilePath ($process.StartTime.Ticks+1);$global:R60Case.Lookup[$number].CommandLine=$process.CommandLine}
    if($global:R60Case.Scenario -eq 'ReusePath'){$global:R60Case.Lookup[$number]=New-FakeProcess $number ($FilePath+'.Other') $process.StartTime.Ticks;$global:R60Case.Lookup[$number].CommandLine=$process.CommandLine}
    $process
}
function Get-Process {param([int]$Id,[string]$Name,[string]$ErrorAction)
    if($Name){return @()};if($global:R60Case.Lookup.ContainsKey($Id)){return $global:R60Case.Lookup[$Id]};return $null
}
function Get-UpgradeListener {param([int]$Port);if($global:R60Case.Listeners.ContainsKey($Port)){return $global:R60Case.Listeners[$Port]};if($Port -eq 7852 -and $global:R60Case.Scenario -eq 'FeedFailure'){return 900};return 0}
function Get-UpgradeProcess {param([int]$Port,[string]$Root);if($global:R60Case.Listeners.ContainsKey($Port)){return $global:R60Case.Lookup[$global:R60Case.Listeners[$Port]]};if($Port -eq 7852 -and $global:R60Case.Scenario -eq 'FeedFailure'){return $global:R60Case.Existing};return $null}
function Stop-UpgradeProcess {param([int]$Port,[string]$Root);$global:R60Case.PortStops.Add($Port);$process=Get-UpgradeProcess $Port $Root;if($process){$process.Kill()}}
function Write-R60Json {param($Path,$Value);if($global:R60Case.Scenario -eq 'ReceiptFailure'){throw 'fixture receipt write failed'};$global:R60Case.Writes[[IO.Path]::GetFileName($Path)]=$Value}
function Wait-R60Ready {param($Process,$Port,$Check);if($global:R60Case.Scenario -eq 'StartupSuccess'){return};throw 'fixture readiness failed before listening'}
function Test-R60Online {param($Trial,$Pin,$Repository);if($global:R60Case.Scenario -eq 'StartupSuccess'){return [pscustomobject]@{hostPid=71;feedPid=72}};throw 'fixture online check must not reach a real endpoint'}
function Invoke-RestMethod {throw 'Real HTTP is forbidden in this fixture'}
function Invoke-WebRequest {throw 'Real HTTP is forbidden in this fixture'}
function Get-CimInstance {param($ClassName,$Filter,$ErrorAction);$number=[int]($Filter -replace '\D','');if(!$global:R60Case.Lookup.ContainsKey($number)){return $null};[pscustomobject]@{CommandLine=$global:R60Case.Lookup[$number].CommandLine}}
function Set-Acl {}
function Get-Acl {[pscustomobject]@{AreAccessRulesProtected=$true}}

foreach($scenario in @('ReceiptFailure','HostTimeout','FeedFailure','ReuseTicks','ReusePath','StartupSuccess')) {
    Invoke-Case ('Startup'+$scenario) {
        $root=New-CaseRoot $scenario
        $null=Write-CaseFile $root '.artifacts/identity-social-followup/server/test-connection.txt' 'Server=127.0.0.1;Port=3307;Database=astraloath_uid_20261128'
        $null=Write-CaseFile $root '.artifacts/windows-r38/server/Cutover.Common.ps1' '# no side effects'
        $null=Write-CaseFile $root '.artifacts/windows-r38/server/Runtime.Common.ps1' 'function Get-R38RuntimeContext {[pscustomobject]@{Output=""}}; function Ensure-R38RuntimeMySql {param($Context,$BootId)}'
        $global:R60Case=@{Scenario=$scenario;Starts=0;Created=[Collections.Generic.List[object]]::new();Lookup=@{};Listeners=@{};Writes=@{};PortStops=[Collections.Generic.List[int]]::new();Existing=(New-FakeProcess 900 (Join-Path $root 'Existing.exe'))}
        $failure=$null
        try{$null=Start-R60Services (Join-Path $root 'Trial') ([pscustomobject]@{appVersion='0.1.29';baselineId=('2'*32);buildId=('3'*32);backendSha256=('a'*64);manifestSha256=('b'*64);gameUrl='http://fixture.invalid';realmId='fixture'}) $root}catch{$failure=$_}
        if($scenario -eq 'StartupSuccess'){
            Assert-Case ($null -eq $failure) ('Valid startup failed inside the fixture: '+(Get-ErrorText $failure))
            Assert-Case ($global:R60Case.Starts -eq 2 -and @($global:R60Case.Created|Where-Object Killed).Count -eq 0) 'Successful startup did not retain exactly its two children.'
            Assert-Case $global:R60Case.Writes.ContainsKey('ServiceState.json') 'Normal startup did not persist the current process identities for later rollback.'
            Assert-Case (@($global:R60Case.Writes['ServiceState.json'].processes).Count -eq 2) 'Current service state did not record both roles.'
            return
        }
        Assert-Case ($null -ne $failure) 'The injected startup failure was not propagated.'
        Assert-Case ($global:R60Case.Starts -eq 1) ('Fixture did not cross the actual Start-Process boundary exactly once: '+(Get-ErrorText $failure))
        $created=$global:R60Case.Created[0]
        if($scenario -in @('ReuseTicks','ReusePath')) {
            Assert-Case (!$global:R60Case.Lookup[$created.Id].Killed) 'PID reuse killed a different process.'
            Assert-Case ((Get-ErrorText $failure) -match 'ownership|identity|reused|changed') 'Changed process identity was not reported as a cleanup failure.'
        } else {
            Assert-Case $created.Killed 'The exact child created by this invocation leaked while not listening or before receipt publication.'
            Assert-Case $created.Waited 'The exact owned child was not awaited after termination.'
        }
        Assert-Case (!$global:R60Case.Existing.Killed) 'An existing host was killed during failed feed startup.'
    }
}

foreach($scenario in @('OutputAncestorLink','ArtifactsRootLink','InputAncestorLink')) {
    Invoke-Case $scenario {
        $root=New-CaseRoot $scenario
        $repo=Join-Path $root 'Repo';$outside=Join-Path $root 'Outside'
        [void][IO.Directory]::CreateDirectory($repo);[void][IO.Directory]::CreateDirectory((Join-Path $outside 'Leaf'))
        $null=Write-CaseFile $outside 'Leaf/Payload.txt' 'artifact fixture only'
        if($scenario -eq 'ArtifactsRootLink') {
            $null=New-Item -ItemType Junction -Path (Join-Path $repo '.artifacts') -Target $outside
            $candidate=Join-Path $repo '.artifacts/NewPrivate'
        } else {
            [void][IO.Directory]::CreateDirectory((Join-Path $repo '.artifacts'))
            $null=New-Item -ItemType Junction -Path (Join-Path $repo '.artifacts/Link') -Target $outside
            $candidate=Join-Path $repo '.artifacts/Link/Leaf/NewPrivate'
        }
        $failure=$null
        try{if($scenario -eq 'InputAncestorLink'){$null=Get-R60Tree (Join-Path $repo '.artifacts/Link/Leaf')}else{$null=Assert-R60Artifacts $repo $candidate}}catch{$failure=$_}
        Assert-Case ($null -ne $failure -and (Get-ErrorText $failure) -match 'reparse|junction|link') 'An existing ancestor junction was accepted before a package/private/input operation.'
        Assert-Case (!(Test-Path -LiteralPath (Join-Path $outside 'Leaf/NewPrivate'))) 'Fixture unexpectedly wrote through its link.'
    }
}
Invoke-Case 'ColdLauncherDependency' {
    $root=New-CaseRoot 'ColdDependency';$repo=$root
    $tokens=$null;$parseErrors=$null;$ast=[Management.Automation.Language.Parser]::ParseFile((Join-Path $suiteRoot 'PackTrialR60.ps1'),[ref]$tokens,[ref]$parseErrors)
    $assignment=$ast.FindAll({param($node)$node -is [Management.Automation.Language.AssignmentStatementAst] -and $node.Left.Extent.Text -ceq '$dependencies'},$true)
    Assert-Case (@($assignment).Count -eq 1) 'Dependencies assignment was not uniquely found.'
    $rhs=$assignment[0].Right
    foreach($literal in $rhs.FindAll({param($node)$node -is [Management.Automation.Language.StringConstantExpressionAst]},$true)) {
        if($literal.Value -match '^(Tools/|\.artifacts/|\.tools/)'){$null=Write-CaseFile $root $literal.Value 'fixture prerequisite'}
    }
    $cold='.artifacts/windows-r38/server/DetachedHostLauncher.cs'
    $coldFile=Write-CaseFile $root $cold 'fixture cold launch source'
    function Resolve-NamePath {param($Path);$Path}
    $block=[scriptblock]::Create($rhs.Extent.Text)
    $rows=@(& $block)
    Assert-Case ($cold -cin $rows.path) 'The source compiled during cold MySQL startup is absent from the package prerequisites.'
    $first=($rows|Where-Object path -CEQ $cold).sha256
    [IO.File]::WriteAllText($coldFile,'changed cold launch source')
    $changed=@(& $block)
    Assert-Case (($changed|Where-Object path -CEQ $cold).sha256 -cne $first) 'Cold launcher dependency was listed without hashing its actual source bytes.'
}

# Switch tests execute a byte-identical copy of the current draft. Only imported
# core/tool files and external commands are substituted, not the switch body.
$fakeCore=@'
function Get-R60Hash($Path){(Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()}
function Read-R60Json($Path){Get-Content -LiteralPath $Path -Raw|ConvertFrom-Json -Depth 100}
function Join-R60Path($Root,$Relative){Join-Path $Root $Relative}
function Get-R60NameHelper($Root){Join-Path $Root 'Tools/Naming/NameHelper.ps1'}
function Assert-R60Package($Trial,$Repository){if($global:R60Switch.Scenario -in @('DamagedTarget','MissingTarget')){throw 'fixture target package is damaged or missing'};$global:R60Switch.NewPin}
function Assert-R60Artifacts($Repository,$Path){$Path}
function Write-R60Json($Path,$Value){
    $global:R60Switch.StateWrites++
    [IO.File]::WriteAllText($Path,($Value|ConvertTo-Json -Depth 30))
    if($global:R60Switch.Scenario -eq 'StateFailure' -and $global:R60Switch.StateWrites -eq 1){throw 'fixture state publication failed after replacement'}
}
function Test-R60Online($Trial,$Pin,$Repository){
    $global:R60Switch.TargetChecks++
    foreach($port in @(7852,5392)){if(!(Get-UpgradeProcess $port $Trial)){throw 'fixture target service absent'}}
    [pscustomobject]@{hostPid=101;feedPid=102}
}
function Start-R60Services($Trial,$Pin,$Repository){
    $global:R60Switch.TargetStarts++
    if($global:R60Switch.Scenario -eq 'RecoveryFailure'){throw 'fixture R60 recovery start failed'}
    $global:R60Switch.Ports[7852]=$Trial;$global:R60Switch.Ports[5392]=$Trial
    [pscustomobject]@{hostPid=101;feedPid=102}
}
function Get-Process {param([int]$Id,[string]$Name,[string]$ErrorAction);if($Name){return @()};if($global:R60Switch.Lookup.ContainsKey($Id)){return $global:R60Switch.Lookup[$Id]};return}
function Get-CimInstance {param($ClassName,$Filter,$ErrorAction);$number=[int]($Filter -replace '\D','');if(!$global:R60Switch.Lookup.ContainsKey($number)){return $null};[pscustomobject]@{CommandLine=$global:R60Switch.Lookup[$number].CommandLine}}
'@
$fakeProcess=@'
function Get-UpgradeListener([int]$Port){$owner=$global:R60Switch.Ports[$Port];if(!$owner){return 0};if($owner -ceq $global:R60Switch.NewRoot){$global:R60Switch.NewPids[$Port]}elseif($owner -ceq $global:R60Switch.OldRoot){if($Port -eq 7852){201}else{202}}else{999}}
function Get-UpgradeProcess([int]$Port,[string]$Root){
    $owner=$global:R60Switch.Ports[$Port]
    if(!$owner){return $null};if($owner -cne $Root){throw 'fixture unknown process identity'}
    if($Root -ceq $global:R60Switch.NewRoot -and $global:R60Switch.Scenario -in @('DamagedTarget','MissingTarget')){throw 'fixture current target DLL hash is unavailable'}
    [pscustomobject]@{Id=(Get-UpgradeListener $Port)}
}
function Stop-UpgradeProcess([int]$Port,[string]$Root){
    $null=Get-UpgradeProcess $Port $Root
    if($global:R60Switch.Ports[$Port]){$global:R60Switch.Stops.Add("$Port|$Root");$global:R60Switch.Ports[$Port]=''}
}
function Set-UpgradeEntry($Source,$Destination){[IO.File]::Copy($Source,$Destination,$true);$global:R60Switch.EntryWrites.Add([IO.File]::ReadAllText($Source))}
'@
$fakeData=@'
$upgradeDb='fixture_only'
function Get-R53Progress($Db,[switch]$IncludeAttendance){[ordered]@{players=@{rows=3;sha256=('c'*64)}}}
function Invoke-R53Sql($Db,$Sql){$global:R60Switch.Journal}
function Test-R53Progress($Before,$After){if(($Before|ConvertTo-Json -Depth 10) -cne ($After|ConvertTo-Json -Depth 10)){throw 'fixture progress changed'}}
'@
$fakeOldStart=@'
param($Repository,$TrialRoot,[switch]$ServicesOnly)
$global:R60Switch.OldStarts++
if($global:R60Switch.Scenario -in @('OldHostFailure','RecoveryFailure')){throw 'fixture old host start failed'}
$global:R60Switch.Ports[7852]=$TrialRoot
if($global:R60Switch.Scenario -eq 'OldFeedFailure'){throw 'fixture old feed start failed'}
$global:R60Switch.Ports[5392]=$TrialRoot
'@
function Invoke-RestMethod {param($Uri,[switch]$NoProxy,$MaximumRedirection,$TimeoutSec);[pscustomobject]@{realmId='undying-memory';minimumAppVersion=$global:R60Switch.OldPin.appVersion}}
function Invoke-WebRequest {param($Uri,[switch]$NoProxy,$MaximumRedirection,$TimeoutSec);$leaf=([uri]$Uri).Segments[-1];[pscustomobject]@{RawContentStream=[IO.MemoryStream]::new([IO.File]::ReadAllBytes((Join-Path $global:R60Switch.OldRoot ('release/'+$leaf))))}}

foreach($scenario in @('HostAbsent','FeedAbsent','BothAbsent','UnknownPort','OldHostFailure','OldFeedFailure','StateFailure','RecoveryFailure','DamagedTarget','MissingTarget','TargetPidReused','TargetPathChanged','TargetCommandChanged','TargetExited','RestartedTarget','RestartReceiptTampered')) {
    Invoke-Case ('Rollback'+$scenario) {
        $root=New-CaseRoot $scenario
        $code=Join-Path $root 'Draft'
        $null=Write-CaseFile $code 'TrialCoreR60.ps1' ([IO.File]::ReadAllText((Join-Path $suiteRoot 'TrialCoreR60.ps1'))+[Environment]::NewLine+$fakeCore)
        [void][IO.Directory]::CreateDirectory($code)
        [IO.File]::Copy((Join-Path $suiteRoot 'SwitchTrialR60.ps1'),(Join-Path $code 'SwitchTrialR60.ps1'))
        $null=Write-CaseFile $root 'Tools/Naming/NameHelper.ps1' 'function Resolve-NamePath {param($Path);$Path};function Get-NameChildItem {param($LiteralPath,$Filter,[switch]$File);Get-ChildItem -LiteralPath $LiteralPath -Filter $Filter -File}'
        $null=Write-CaseFile $root 'Tools/ProjectEnvironment.ps1' 'function Initialize-AstralProjectEnvironment {param($RepositoryRoot)}'
        $null=Write-CaseFile $root 'Tools/LocalPlay/LocalUpgrade.Process.ps1' $fakeProcess
        $null=Write-CaseFile $root 'Tools/LocalPlay/R53Upgrade.Data.ps1' $fakeData
        $old=Join-Path $root '.artifacts/windows-r59';$next=Join-Path $root '.artifacts/windows-r60'
        $entry=Write-CaseFile $root '.artifacts/windows-r52/local/Start-R52IsolatedTrial.ps1' 'target entry'
        $saved=Write-CaseFile $root '.artifacts/arena-r60/private/upgrade/SourceEntry.ps1' 'source entry'
        $redirect=Write-CaseFile $root '.artifacts/windows-r60/local/EntryTrialR60.ps1' 'target entry'
        $null=Write-CaseFile $root '.artifacts/arena-r60/private/upgrade/TargetEntry.ps1' 'target entry'
        $null=Write-CaseFile $root '.artifacts/windows-r59/local/Start-R59IsolatedTrial.ps1' $fakeOldStart
        $oldPin=[ordered]@{version=59;appVersion=('{0}.{1}.{2}' -f 0,1,28);baselineId=('1'*32)}
        foreach($pair in @(@('backend/AstralOath.Server.dll','backendSha256'),@('backend/AstralOath.Shared.dll','sharedSha256'),@('backend/AstralOath.Battle.dll','battleSha256'),@('release/manifest.json','manifestSha256'),@('release/manifest.sig','signatureSha256'),@('client/AstralOath.exe','clientSha256'),@('client/player-baseline.json','baselineSha256'))){
            $body=if($pair[0] -eq 'release/manifest.json'){'{"version":59,"schemaVersion":3,"files":[]}'}else{'fixture immutable bytes'}
            $file=Write-CaseFile $old $pair[0] $body;$oldPin[$pair[1]]=(Get-FileHash -LiteralPath $file).Hash.ToLowerInvariant()
        }
        $null=Write-CaseFile $old 'local/trial-identity.json' ($oldPin|ConvertTo-Json)
        $sourceHash=(Get-FileHash -LiteralPath $saved).Hash.ToLowerInvariant()
        $targetDll=Write-CaseFile $next 'backend/AstralOath.Server.dll' 'expected target module at activation'
        $targetPin=[pscustomobject]@{version=60;appVersion='0.1.29';baselineId=('2'*32);buildId=('3'*32);realmId='undying-memory';gameUrl='http://127.0.0.1:7852';feedUrl='http://127.0.0.1:5392';backendSha256=(Get-FileHash -LiteralPath $targetDll).Hash.ToLowerInvariant();sharedSha256=('b'*64);battleSha256=('c'*64);manifestSha256=('d'*64);signatureSha256=('e'*64)}
        $lookup=@{};$processRecords=@(foreach($port in @(7852,5392)){
            $number=if($port -eq 7852){101}else{102}
            $executable=if($port -eq 7852){Join-Path $root '.tools/dotnet/dotnet.exe'}else{Join-Path $root '.tools/python/cpython-3.12.12-windows-x86_64-none/python.exe'}
            $pattern=if($port -eq 7852){'"?'+[regex]::Escape((Join-Path $next 'backend/AstralOath.Server.dll'))+'"?\s*$'}else{'-I\s+-m\s+http\.server\s+5392\s+--bind\s+127\.0\.0\.1\s+--directory\s+"?'+[regex]::Escape((Join-Path $next 'release'))+'"?\s*$'}
            $launchHash=if($port -eq 7852){$targetPin.backendSha256}else{$targetPin.manifestSha256}
            $process=New-FakeProcess $number $executable
            $process|Add-Member NoteProperty Port $port;$process|Add-Member NoteProperty OwnerRoot $next
            $process.CommandLine=if($port -eq 7852){'"'+$executable+'" "'+(Join-Path $next 'backend/AstralOath.Server.dll')+'"'}else{'"'+$executable+'" -I -m http.server 5392 --bind 127.0.0.1 --directory "'+(Join-Path $next 'release')+'"'}
            $lookup[$number]=$process
            [pscustomobject]@{pid=$number;port=$port;startUtcTicks=[string]$process.StartTime.Ticks;executable=$executable;commandPattern=$pattern;launchHash=$launchHash}
        })
        $stateFile=Write-CaseFile $root '.artifacts/arena-r60/private/upgrade/CutoverState.json' (@{formatVersion=2;status='active';version=60;sourceVersion=59;baselineId=('2'*32);sourceEntryHash=$sourceHash;newEntryHash=(Get-FileHash -LiteralPath $redirect).Hash.ToLowerInvariant();target=$targetPin;processes=$processRecords}|ConvertTo-Json -Depth 20)
        $journal=@(for($i=1;$i -le 37;$i++){$leaf=$i.ToString('D3')+'Fixture.sql';$file=Write-CaseFile $root ('Server/Host/Foundation/Migrations/'+$leaf) 'SELECT 1;';$hash=(Get-FileHash -LiteralPath $file).Hash;"$leaf`t$hash"})
        $global:R60Switch=@{Scenario=$scenario;OldRoot=$old;NewRoot=$next;NewPin=$targetPin;OldPin=[pscustomobject]$oldPin;Lookup=$lookup;
            Ports=@{7852=$next;5392=$next};NewPids=@{7852=101;5392=102};OldStarts=0;TargetStarts=0;TargetChecks=0;StateWrites=0;Stops=[Collections.Generic.List[string]]::new();EntryWrites=[Collections.Generic.List[string]]::new();Journal=$journal}
        if($scenario -in @('HostAbsent','BothAbsent')){$global:R60Switch.Ports[7852]=''}
        if($scenario -in @('FeedAbsent','BothAbsent')){$global:R60Switch.Ports[5392]=''}
        if($scenario -eq 'UnknownPort'){$global:R60Switch.Ports[5392]='unowned fixture'}
        if($scenario -eq 'DamagedTarget'){[IO.File]::WriteAllText($targetDll,'corrupted after activation')}
        if($scenario -eq 'MissingTarget'){[IO.File]::Delete($targetDll);[IO.File]::Delete($redirect)}
        if($scenario -eq 'TargetPidReused'){$lookup[101].StartTime=$lookup[101].StartTime.AddTicks(1)}
        if($scenario -eq 'TargetPathChanged'){$lookup[101].Path+='Other'}
        if($scenario -eq 'TargetCommandChanged'){$lookup[101].CommandLine+=' --unexpected'}
        if($scenario -eq 'TargetExited'){$lookup.Remove(101);$global:R60Switch.Ports[7852]=''}
        if($scenario -in @('RestartedTarget','RestartReceiptTampered')){
            $runtimeRecords=@(foreach($record in $processRecords){
                $copy=$record|Select-Object *;$oldProcess=$lookup[$copy.pid];$number=[int]$copy.pid+10
                $process=New-FakeProcess $number $copy.executable ($oldProcess.StartTime.Ticks+20)
                $process|Add-Member NoteProperty Port $copy.port;$process|Add-Member NoteProperty OwnerRoot $next;$process.CommandLine=$oldProcess.CommandLine
                $lookup.Remove([int]$copy.pid);$lookup[$number]=$process;$global:R60Switch.NewPids[[int]$copy.port]=$number
                $copy.pid=$number;$copy.startUtcTicks=[string]$process.StartTime.Ticks;$copy
            })
            $receipt=@{formatVersion=1;version=60;appVersion=$targetPin.appVersion;baselineId=$targetPin.baselineId;buildId=$targetPin.buildId;backendSha256=$targetPin.backendSha256;manifestSha256=$targetPin.manifestSha256;processes=$runtimeRecords}
            if($scenario -eq 'RestartReceiptTampered'){$receipt.backendSha256='f'*64}
            $null=Write-CaseFile $next 'local/runtime/ServiceState.json' ($receipt|ConvertTo-Json -Depth 20)
        }
        $failure=$null
        try{& (Join-Path $code 'SwitchTrialR60.ps1') -Mode Rollback -Repository $root -ExpectedEntryHash $sourceHash | Out-Null}catch{$failure=$_}
        if($scenario -in @('UnknownPort','TargetPidReused','TargetPathChanged','TargetCommandChanged','RestartReceiptTampered')) {
            Assert-Case ($null -ne $failure) 'An unknown listener was accepted.'
            Assert-Case ($global:R60Switch.Stops.Count -eq 0 -and $global:R60Switch.EntryWrites.Count -eq 0) 'Unknown listener caused a stop/entry mutation.'
            Assert-Case (@($lookup.Values|Where-Object Killed).Count -eq 0) 'Invalid recorded ownership killed a process before all roles were validated.'
        } elseif($scenario -in @('HostAbsent','FeedAbsent','BothAbsent','DamagedTarget','MissingTarget','TargetExited','RestartedTarget')) {
            Assert-Case ($null -eq $failure) ('An absent target service prevented rollback: '+(Get-ErrorText $failure))
            Assert-Case ($global:R60Switch.OldStarts -eq 1) 'Source service restoration did not run exactly once.'
            Assert-Case ([IO.File]::ReadAllText($entry) -ceq 'source entry') 'Original external entry was not restored.'
            Assert-Case ((Get-Content -Raw $stateFile|ConvertFrom-Json).status -ceq 'rolledBack') 'Rollback state was not published.'
        } else {
            Assert-Case ($null -ne $failure) 'The rollback failure was not propagated.'
            Assert-Case ($global:R60Switch.TargetStarts -eq 1) 'Failed rollback did not attempt to restore R60 services.'
            Assert-Case ([IO.File]::ReadAllText($entry) -ceq 'target entry') 'Failed rollback did not restore R60 external entry.'
            if($scenario -eq 'RecoveryFailure') {
                $messages=Get-ErrorText $failure
                Assert-Case ($messages -match 'old host start failed' -and $messages -match 'R60 recovery start failed') 'Original and target recovery exceptions were not both retained.'
            } else {
                Assert-Case ($global:R60Switch.Ports[7852] -ceq $next -and $global:R60Switch.Ports[5392] -ceq $next) 'Failed rollback left target services absent.'
                Assert-Case ((Get-Content -Raw $stateFile|ConvertFrom-Json).status -ceq 'active') 'Failed rollback left a durable rolledBack state while R60 was restored.'
            }
        }
    }
}
$rows=@($results)
$report=[ordered]@{format='AstralOathR60FailureFixtures';utc=[datetime]::UtcNow.ToString('o');total=$rows.Count;passed=@($rows|Where-Object passed).Count;failed=@($rows|Where-Object {!$_.passed}).Count;
    realProcessStarts=0;realProcessKills=0;realNetworkCalls=0;realDatabaseCalls=0;fixtureRoot=$fixtureRoot;cases=$rows;
    sources=@(Get-ChildItem -LiteralPath $suiteRoot -Filter '*.ps1'|ForEach-Object {[ordered]@{name=$_.Name;sha256=(Get-FileHash -LiteralPath $_.FullName).Hash.ToLowerInvariant()}})}
$receiptPath=[IO.Path]::GetFullPath($Receipt)
$receiptBase=[IO.Path]::GetFullPath((Join-Path $suiteRoot '../../.artifacts'))
if(!$receiptPath.StartsWith($receiptBase+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)){throw 'Receipt must remain in the owning project artifacts.'}
Assert-R60NoReparse $receiptPath
[IO.File]::WriteAllText($receiptPath,($report|ConvertTo-Json -Depth 30),[Text.UTF8Encoding]::new($false))
$rows | ForEach-Object {"$(if($_.passed){'PASS'}else{'FAIL'}) $($_.name) $(if($_.passed){''}else{$_.error})"}
Write-Output "total=$($report.total), passed=$($report.passed), failed=$($report.failed); real services/DB/processes=0"
if($report.failed){exit 1}
