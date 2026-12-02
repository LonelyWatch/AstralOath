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

function New-SchemaProgress {
    $value=[ordered]@{}
    foreach($name in @('arena_tower_battle','merurin_attendance_claim')+@(0..70|ForEach-Object {'legacy_'+$_.ToString('D2')})){
        $value[$name]=[ordered]@{rows=1;sha256=('c'*64)}
    }
    $value
}
function New-SchemaJournal {
    @(1..38|ForEach-Object {$(if($_ -eq 38){'038BattleReplay.sql'}else{$_.ToString('D3')+'Fixture.sql'})+"`t"+('A'*64)})
}
Invoke-Case 'Schema38JournalChecksOriginalPrefix' {
    $expected=New-SchemaJournal
    Assert-R60SchemaJournal $expected $expected 38
    Assert-R60SchemaJournal $expected[0..36] $expected 37
    foreach($bad in @(@{index=0;count=38},@{index=37;count=38},@{index=-1;count=37})){
        $rows=@($expected|Select-Object -First $bad.count)
        if($bad.index -ge 0){$rows[$bad.index]=$rows[$bad.index].Replace(('A'*64),('B'*64))}
        $failure=$null;try{Assert-R60SchemaJournal $rows $expected 38}catch{$failure=$_}
        Assert-Case ($null -ne $failure) 'An altered source/038 checksum or incomplete target journal was accepted.'
    }
}
Invoke-Case 'Schema38ProgressGuardsAllOriginalTables' {
    $before=New-SchemaProgress;$after=New-SchemaProgress
    $after['battle_record']=@{rows=0;sha256=('d'*64)};$after['battle_replay_step']=@{rows=0;sha256=('d'*64)}
    Test-R60SchemaProgress $before $after -RequireReplayEmpty
    foreach($table in @('arena_tower_battle','merurin_attendance_claim','legacy_00','battle_record')){
        $original=$after[$table];$after[$table]=@{rows=1;sha256=('f'*64)}
        $failure=$null;try{Test-R60SchemaProgress $before $after -RequireReplayEmpty}catch{$failure=$_}
        Assert-Case ($null -ne $failure) ('Changed original data or nonempty new table was accepted: '+$table)
        $after[$table]=$original
    }
    $after['unexpected']=@{rows=0;sha256=('d'*64)}
    $failure=$null;try{Test-R60SchemaProgress $before $after -RequireReplayEmpty}catch{$failure=$_}
    Assert-Case ($null -ne $failure) 'An unexpected third new table was ignored.'
}
Invoke-Case 'Schema38RollbackPreservesExistingReplayRows' {
    $before=New-SchemaProgress
    $before['battle_record']=@{rows=4;sha256=('d'*64)};$before['battle_replay_step']=@{rows=9;sha256=('e'*64)}
    $after=New-SchemaProgress
    $after['battle_record']=@{rows=4;sha256=('d'*64)};$after['battle_replay_step']=@{rows=9;sha256=('e'*64)}
    Test-R60SchemaProgress $before $after
    $after['battle_replay_step']=@{rows=8;sha256=('f'*64)}
    $failure=$null;try{Test-R60SchemaProgress $before $after}catch{$failure=$_}
    Assert-Case ($null -ne $failure) 'Rollback discarded an existing replay row without detection.'
}
Invoke-Case 'Schema38DigestIncludesQuickAndAttendance' {
    $global:R60SchemaQuick=$false
    function Invoke-R60SchemaSql {param($Repository,$Db,$Sql)
        if($Sql -match '^SELECT table_name,column_name'){
            foreach($name in (New-SchemaProgress).Keys){"$name`tid";if($name -ceq 'arena_tower_battle'){"$name`tquick"}}
            return
        }
        if($Sql -match 'FROM `arena_tower_battle`' -and $Sql.Contains('`quick`') -and $global:R60SchemaQuick){return ('b'*64)}
        ('a'*64)
    }
    $root=New-CaseRoot 'SchemaDigest'
    $before=Get-R60Progress $root 'astraloath_r53_rehearsal_111111111111'
    Assert-Case ($before.Count -eq 73 -and $before.Contains('merurin_attendance_claim')) 'A complete source snapshot omitted original tables or attendance.'
    $global:R60SchemaQuick=$true
    $after=Get-R60Progress $root 'astraloath_r53_rehearsal_111111111111'
    Assert-Case ($before['arena_tower_battle'].sha256 -cne $after['arena_tower_battle'].sha256) 'The legacy quick projection silently omitted a real column change.'
}
Invoke-Case 'Schema38RequiresRealOldDllCompatibility' {
    $tables=New-SchemaProgress
    foreach($name in @('battle_record','battle_replay_step')){$tables[$name]=@{rows=0;sha256=('d'*64)}}
    $tables['foundation_migrations']=@{rows=38;sha256=('d'*64)}
    $proof=[pscustomobject]@{formatVersion=1;sourceVersion=59;targetSchemaVersion=38;oldBackendSha256=('a'*64);schema=('battle_record_'+('1'*32));
        oldEmbeddedMigrations=37;journal=(New-SchemaJournal);migrateNoop=$true;normalQueryPassed=$true;allTableDigestsUnchanged=$true;tableCount=76;before=$tables;after=$tables}
    Assert-R60OldCompatibility $proof ('a'*64) (New-SchemaJournal)
    foreach($field in @('migrateNoop','normalQueryPassed','allTableDigestsUnchanged')){
        $proof.$field=$false;$failure=$null
        try{Assert-R60OldCompatibility $proof ('a'*64) (New-SchemaJournal)}catch{$failure=$_}
        Assert-Case ($null -ne $failure) ('Missing real old-DLL evidence was accepted: '+$field)
        $proof.$field=$true
    }
    $failure=$null;try{Assert-R60OldCompatibility $proof ('b'*64) (New-SchemaJournal)}catch{$failure=$_}
    Assert-Case ($null -ne $failure) 'A proof for another old backend was accepted.'
}
Invoke-Case 'Schema38HostConfigPinsReplayArchive' {
    $pin=[pscustomobject]@{version=60;appVersion='0.2.0';schemaVersion=38;sourceSchemaVersion=37;buildId=('3'*32)}
    $settings=Get-R60HostSettings $pin
    Assert-Case ($settings.BattleReplay__PresentationArchiveId -ceq ('3'*32)) 'Replay archive identity was not derived from the actual target build.'
    Assert-Case ($settings.Entry__MinimumAppVersion -ceq '0.2.0') 'The target host admission version must use the new 0.2.0 mother.'
    $oldApp=$pin.PSObject.Copy();$oldApp.appVersion='0.1.28';$rejected=$null
    try{$null=Get-R60HostSettings $oldApp}catch{$rejected=$_}
    Assert-Case ($null -ne $rejected) 'The distributed R59 application was accepted as the new mother contract.'
    $first=Get-R60HostConfigHash $pin
    Assert-Case ($first -cmatch '^[a-f0-9]{64}$') 'Missing nonsecret host configuration digest.'
    $pin.buildId=('4'*32)
    Assert-Case ((Get-R60HostConfigHash $pin) -cne $first) 'Replay archive changes did not change the recorded configuration identity.'
}
Invoke-Case 'Schema38OriginalTableSetIsExact' {
    $expected=@((New-SchemaProgress).Keys)
    $tables=New-SchemaProgress
    Assert-R60TableNames $tables $expected 37
    $tables.Remove('legacy_00');$tables['unexpected']=@{rows=1;sha256=('c'*64)}
    $failure=$null;try{Assert-R60TableNames $tables $expected 37}catch{$failure=$_}
    Assert-Case ($null -ne $failure) 'A replacement table passed because the total still equalled73.'
}
Invoke-Case 'ArchiveFeedArgumentsAndIdentityAreExact' {
    $root=New-CaseRoot 'FeedArguments';$repository=Join-Path $root 'Repository Space';$trial=Join-Path $root 'Trial Space'
    $arguments=@(Get-R60FeedArguments $trial $repository)
    $expected=@('-I',('"'+(Join-Path $trial 'local/ArchiveFeed.py')+'"'),'--bind','127.0.0.1','--port','5392',
        '--current-root',('"'+(Join-Path $trial 'release')+'"'),'--archive-root',('"'+(Join-Path $repository '.artifacts/releases')+'"'),
        '--trust',('"'+(Join-Path $trial 'local/FeedTrust.json')+'"'))
    Assert-Case (($arguments|ConvertTo-Json -Compress) -ceq ($expected|ConvertTo-Json -Compress)) 'Feed argv lost quoting, roots or the pinned public trust file.'
    $pattern=Get-R60FeedPattern $trial $repository
    $command='"python.exe" '+($arguments -join ' ')
    Assert-Case ($command -cmatch $pattern) 'Actual pinned feed argv failed its process-ownership pattern.'
    Assert-Case (($command+' --unexpected') -cnotmatch $pattern) 'Extra arguments bypassed feed process ownership.'
    Assert-Case (('python.exe -I -m http.server 5392 --bind 127.0.0.1 --directory "'+(Join-Path $trial 'release')+'"') -cnotmatch $pattern) 'The old anonymous HTTP server was mistaken for the archive-aware feed.'
}
Invoke-Case 'ArchiveFeedLaunchHashBindsScriptTrustAndManifest' {
    $pin=[pscustomobject]@{manifestSha256=('a'*64);feedScriptSha256=('b'*64);feedTrustSha256=('c'*64)}
    $first=Get-R60FeedLaunchHash $pin
    Assert-Case ($first -cmatch '^[a-f0-9]{64}$') 'Missing feed configuration identity.'
    foreach($field in @('manifestSha256','feedScriptSha256','feedTrustSha256')){
        $original=$pin.$field;$pin.$field='d'*64
        Assert-Case ((Get-R60FeedLaunchHash $pin) -cne $first) ('Feed launch identity ignored '+$field)
        $pin.$field=$original
    }
}
Invoke-Case 'ReplayIdentityIsDerivedFromTheSameBuildAndMother' {
    $root=New-CaseRoot 'ReplayIdentity'
    $identity=[ordered]@{archiveId=('1'*32);baselineId=('2'*32);platform='StandaloneWindows64';architecture='x64';
        presentationContract=1;presentationPackage='ReplayArchive';packageVersion='foundation-60'}
    $path=Write-CaseFile $root 'ReplayIdentity.json' ($identity|ConvertTo-Json)
    Assert-R60PresentationIdentity $root ('1'*32) ('2'*32)
    foreach($field in @('archiveId','baselineId','presentationPackage','packageVersion')){
        $before=$identity[$field];$identity[$field]='wrong';[IO.File]::WriteAllText($path,($identity|ConvertTo-Json))
        $failure=$null;try{Assert-R60PresentationIdentity $root ('1'*32) ('2'*32)}catch{$failure=$_}
        Assert-Case ($null -ne $failure) ('Wrong signed presentation metadata was accepted: '+$field)
        $identity[$field]=$before
    }
}

Invoke-Case 'UnityBuiltInSpacePathJoins' {
    $root=New-CaseRoot 'UnitySpaceJoin'
    $relative='AstralOath_Data/Resources/unity default resources'
    $actual=Join-R60Path $root $relative
    $expected=[IO.Path]::Combine($root,'AstralOath_Data','Resources','unity default resources')
    Assert-Case ($actual -ceq $expected) 'The Unity built-in path was rejected, trimmed or otherwise changed.'
    $actual=Join-R60Path $root 'Unity  Data/unit  fixture.bytes'
    $expected=[IO.Path]::Combine($root,'Unity  Data','unit  fixture.bytes')
    Assert-Case ($actual -ceq $expected) 'Internal repeated spaces were folded or otherwise changed.'
}
Invoke-Case 'UnityBuiltInSpaceFileCopies' {
    $root=New-CaseRoot 'UnitySpaceCopy'
    $source=Join-Path $root 'Source';$destination=Join-Path $root 'Destination'
    $relative='AstralOath_Data/Resources/unity default resources'
    $sourceFile=Write-CaseFile $source $relative 'Unity built-in fixture bytes'
    $rows=@(Get-R60Tree $source)
    Assert-Case ($rows.Count -eq 1 -and $rows[0].path -ceq $relative) 'Real inventory changed the Unity file identity.'
    Copy-R60Files $source $destination $rows
    $copied=[IO.Path]::Combine($destination,'AstralOath_Data','Resources','unity default resources')
    Assert-Case ([IO.File]::ReadAllText($copied) -ceq 'Unity built-in fixture bytes') 'Copy failed to preserve the real file bytes.'
    Assert-Case ([IO.File]::ReadAllText($sourceFile) -ceq 'Unity built-in fixture bytes') 'Copy changed its input.'
}
Invoke-Case 'PackagePathRejectsUnsafeAliases' {
    $root=New-CaseRoot 'InvalidRelative'
    $invalid=@('', ' ', '/root/file', '\root\file', '//server/share', 'C:/root/file', 'C:relative', '../file', 'root/../file',
        './file', 'root/./file', 'root//file', 'root/', 'root /file', 'root/ file', 'root/file ', 'root./file',
        'root/file.', 'root/ .. /file', 'root\file', 'root/file:stream', 'root/file?', 'root/file*',
        'root/file"', 'root/file<', 'root/file>', 'root/file|', "root/file`tname", "root/file`nname", "root/file$([char]0)name",
        "root/file`n", "root/file`r", "root/file$([char]1)",
        'CON', 'PRN', 'AUX', 'NUL', 'COM1', 'LPT1', 'root/con.txt', 'root/nul.dat', 'root/COM9.bytes', 'root/Lpt9/file',
        'root/CON .txt', 'root/LPT1 .dat')
    $accepted=[Collections.Generic.List[string]]::new()
    foreach($relative in $invalid) {
        $failure=$null
        try{$null=Join-R60Path $root $relative}catch{$failure=$_}
        if($null -eq $failure){$accepted.Add($relative)}
    }
    Assert-Case ($accepted.Count -eq 0) ('Unsafe package paths were accepted: '+(@($accepted)|ConvertTo-Json -Compress))
}
Invoke-Case 'SpaceFileCopyRefusesAncestorJunction' {
    $root=New-CaseRoot 'UnitySpaceLink'
    $source=Join-Path $root 'Source';$destination=Join-Path $root 'Destination';$outside=Join-Path $root 'Outside'
    $relative='Unity Data/Resources/unity default resources'
    $null=Write-CaseFile $source $relative 'Must never be copied through a link'
    [void][IO.Directory]::CreateDirectory((Join-Path $destination 'Unity Data'))
    [void][IO.Directory]::CreateDirectory($outside)
    $null=New-Item -ItemType Junction -Path (Join-Path $destination 'Unity Data/Resources') -Target $outside
    $rows=@(Get-R60Tree $source)
    $failure=$null
    try{Copy-R60Files $source $destination $rows}catch{$failure=$_}
    Assert-Case ($null -ne $failure -and (Get-ErrorText $failure) -match 'reparse|junction|link') 'Space-bearing path bypassed the real ancestor junction guard.'
    Assert-Case (!(Test-Path -LiteralPath (Join-Path $outside 'unity default resources'))) 'Copy wrote through the ancestor junction.'
}

function New-BuildInputFixture([string]$Name,[bool]$Separate=$true) {
    $root=New-CaseRoot $Name
    $motherVersion=if($Separate){59}else{60};$motherId='1'*32;$contentId=if($Separate){'3'*32}else{$motherId}
    $mother=Join-Path $root "player-v$motherVersion-$motherId"
    $content=if($Separate){Join-Path $root "hot-v60-$contentId"}else{$mother}
    $player=[ordered]@{formatVersion=1;baselineId=('2'*32);appVersion='0.2.0';platform='StandaloneWindows64';architecture='x64';requiresDownloadedContent=$true;contentVersion=0}
    $stripped=@(foreach($name in @('mscorlib','System.Runtime')){
        $file=Write-CaseFile $mother ('stripped-aot/'+$name+'.dll') ('Frozen mother '+$name)
        @{name=$name;size=(Get-Item $file).Length;sha256=Get-R60Hash $file}
    })
    $entry=@{entryAssembly='AstralOath.Client.FoundationDemo';entryType='AstralOath.Client.FoundationDemo.FoundationEntry'}
    $package=[ordered]@{profileId='Foundation';packageName='Foundation';entryAssembly=$entry.entryAssembly;entryType=$entry.entryType;
        baselineId=$player.baselineId;contentVersion=$motherVersion;packageDirectory="bundles/StandaloneWindows64/Foundation/foundation-$motherVersion";replayPackageDirectory="bundles/StandaloneWindows64/ReplayArchive/foundation-$motherVersion"}
    $archive=[ordered]@{profileId='Foundation';packageName='Foundation';entryAssembly=$entry.entryAssembly;entryType=$entry.entryType;player=$player;
        variant='Win64';development=$true;contentVersion=$motherVersion;strippedAssemblies=$stripped;metadataAssemblies=@($stripped[0])}
    $null=Write-CaseFile $mother 'player-baseline.json' ($player|ConvertTo-Json -Depth 20)
    $null=Write-CaseFile $mother 'baseline.complete.json' ($archive|ConvertTo-Json -Depth 20)
    $null=Write-CaseFile $mother 'package.complete.json' ($package|ConvertTo-Json -Depth 20)
    $current=($package|ConvertTo-Json|ConvertFrom-Json);$current.contentVersion=60
    $current.packageDirectory='bundles/StandaloneWindows64/Foundation/foundation-60';$current.replayPackageDirectory='bundles/StandaloneWindows64/ReplayArchive/foundation-60'
    $null=Write-CaseFile $content 'package.complete.json' ($current|ConvertTo-Json -Depth 20)
    foreach($rootAndPackage in @(@($mother,$package),@($content,$current))){
        foreach($relative in @($rootAndPackage[1].packageDirectory,$rootAndPackage[1].replayPackageDirectory)){
            $folder=Join-Path $rootAndPackage[0] $relative;$name=if($relative.Contains('/ReplayArchive/')){'ReplayArchive'}else{'Foundation'}
            $null=Write-CaseFile $folder ($name+'.version') (Split-Path -Leaf $relative)
        }
    }
    $snapshot='sources/Assets/Game/HotUpdate/Generated'
    $hot=Write-CaseFile $content ($snapshot+'/hot/'+$entry.entryAssembly+'.bytes') 'Frozen hot code'
    foreach($row in $stripped){$null=Write-CaseFile $content ($snapshot+'/aot/'+$row.name+'.bytes') ([IO.File]::ReadAllText((Join-Path $mother ('stripped-aot/'+$row.name+'.dll'))))}
    $code=[ordered]@{formatVersion=1;baselineId=$player.baselineId;platform=$player.platform;architecture=$player.architecture;entryAssembly=$entry.entryAssembly;entryType=$entry.entryType;
        assemblies=@(@{name=$entry.entryAssembly;size=(Get-Item $hot).Length;sha256=Get-R60Hash $hot});aotMetadata=$stripped}
    $null=Write-CaseFile $content ($snapshot+'/manifest.json') ($code|ConvertTo-Json -Depth 20)
    [pscustomobject]@{Root=$root;Mother=$mother;Content=$content;Baseline=$player.baselineId;Package=$current;Player=$player;Archive=$archive;Code=$code;Snapshot=$snapshot;MotherId=$motherId;ContentId=$contentId}
}
Invoke-Case 'BuildSourcesSeparateMother59AndContent60' {
    $f=New-BuildInputFixture 'SeparateBuildInputs'
    $before=@(Get-R60Tree $f.Root)|ConvertTo-Json -Depth 20
    $inputs=Get-R60BuildInputs $f.Mother $f.Content $f.Baseline
    Assert-Case ($inputs.MotherRoot -ceq $f.Mother -and $inputs.ContentRoot -ceq $f.Content -and $inputs.MotherContentVersion -eq 59 -and $inputs.BuildId -ceq $f.ContentId -and $inputs.MotherBuildId -ceq $f.MotherId) 'Runtime/archive and current resources were not kept as distinct immutable inputs.'
    Assert-Case ($before -ceq (@(Get-R60Tree $f.Root)|ConvertTo-Json -Depth 20)) 'Build validation rewrote a source receipt, directory or frozen DLL.'
}
Invoke-Case 'BuildSourcesSinglePlayer60RemainsExplicit' {
    $f=New-BuildInputFixture 'SingleBuildInputs' $false
    $inputs=Get-R60BuildInputs $f.Mother '' $f.Baseline
    Assert-Case ($inputs.ContentRoot -ceq $f.Mother -and $inputs.MotherContentVersion -eq 60 -and $inputs.BuildId -ceq $inputs.MotherBuildId) 'The old actual single-player60 input path was lost.'
}
foreach($scenario in @('WrongBaseline','WrongPlatform','WrongApp','WrongCurrentVersion','MissingReplay','WrongEntry','ChangedAotBytes','DifferentAotIdentity','MissingInitialMetadata','UnknownAotName','MissingStripped','ExtraStripped','MotherReceiptChanged')) {
    Invoke-Case ('BuildSourcesReject'+$scenario) {
        $f=New-BuildInputFixture ('Build'+$scenario)
        $null=Get-R60BuildInputs $f.Mother $f.Content $f.Baseline
        switch($scenario){
            'WrongBaseline' {$f.Package.baselineId='9'*32}
            'WrongPlatform' {$f.Code.platform='Android'}
            'WrongApp' {$f.Player.appVersion='0.1.28';$null=Write-CaseFile $f.Mother 'player-baseline.json' ($f.Player|ConvertTo-Json -Depth 20)}
            'WrongCurrentVersion' {$f.Package.contentVersion=61}
            'MissingReplay' {$f.Package.replayPackageDirectory=''}
            'WrongEntry' {$f.Package.entryType='Other.Entry'}
            'ChangedAotBytes' {$null=Write-CaseFile $f.Content ($f.Snapshot+'/aot/mscorlib.bytes') 'Altered AOT bytes'}
            'DifferentAotIdentity' {$f.Code.aotMetadata[0].sha256='f'*64}
            'MissingInitialMetadata' {$f.Code.aotMetadata=@($f.Code.aotMetadata[1])}
            'UnknownAotName' {$f.Code.aotMetadata+=@{name='NotInMother';size=4;sha256=('f'*64)}}
            'MissingStripped' {[IO.File]::Delete((Join-Path $f.Mother 'stripped-aot/mscorlib.dll'))}
            'ExtraStripped' {$null=Write-CaseFile $f.Mother 'stripped-aot/Unarchived.dll' 'not archived'}
            'MotherReceiptChanged' {$f.Archive.contentVersion=60;$null=Write-CaseFile $f.Mother 'baseline.complete.json' ($f.Archive|ConvertTo-Json -Depth 20)}
        }
        $null=Write-CaseFile $f.Content 'package.complete.json' ($f.Package|ConvertTo-Json -Depth 20)
        $null=Write-CaseFile $f.Content ($f.Snapshot+'/manifest.json') ($f.Code|ConvertTo-Json -Depth 20)
        $failure=$null;try{$null=Get-R60BuildInputs $f.Mother $f.Content $f.Baseline}catch{$failure=$_}
        Assert-Case ($null -ne $failure) ('Unsafe separate-build input was accepted: '+$scenario)
    }
}
Invoke-Case 'BuildProofsPreserveBothOriginalReceiptsAndRejectTampering' {
    $f=New-BuildInputFixture 'FrozenBuildProofs';$inputs=Get-R60BuildInputs $f.Mother $f.Content $f.Baseline
    $trial=Join-Path $f.Root 'Trial';$null=Write-CaseFile $trial 'client/player-baseline.json' ([IO.File]::ReadAllText((Join-Path $f.Mother 'player-baseline.json')))
    Write-R60BuildProofs $trial $inputs
    $pin=[pscustomobject]@{formatVersion=4;baselineId=$f.Baseline;buildId=$f.ContentId;motherBuildId=$f.MotherId;motherContentVersion=59;separateContentBuild=$true}
    Assert-R60BuildProofs $trial $pin
    foreach($pair in @(@('mother/package.complete.json',$f.Mother),@('mother/baseline.complete.json',$f.Mother),@('current/package.complete.json',$f.Content))){
        $proof=Join-Path $trial ('local/proofs/'+$pair[0]);$source=Join-Path $pair[1] (Split-Path -Leaf $pair[0])
        Assert-Case ((Get-R60Hash $proof) -ceq (Get-R60Hash $source)) 'The source receipt was reconstructed instead of preserving its exact bytes.'
    }
    $path=Join-Path $trial 'local/proofs/current/package.complete.json';$bad=Read-R60Json $path;$bad.baselineId='9'*32;Write-R60Json $path $bad
    $failure=$null;try{Assert-R60BuildProofs $trial $pin}catch{$failure=$_}
    Assert-Case ($null -ne $failure) 'Prepared proof checks ignored a changed current baseline.'
}
Invoke-Case 'PackageFormat3IsRejectedBeforeOtherPackageChecks' {
    $root=New-CaseRoot 'OldFormatPackage'
    $pin=@{formatVersion=3;version=60;schemaVersion=38;sourceSchemaVersion=37;appVersion='0.2.0';baselineId=('2'*32);buildId=('3'*32);realmId='undying-memory';gameUrl='http://127.0.0.1:7852';feedUrl='http://127.0.0.1:5392';manifestSha256=('a'*64);feedScriptSha256=('b'*64);feedTrustSha256=('c'*64);files=@();dependencies=@()}
    $null=Write-CaseFile $root 'local/trial-identity.json' ($pin|ConvertTo-Json)
    $failure=$null;try{$null=Assert-R60Package $root $root}catch{$failure=$_}
    Assert-Case ($null -ne $failure -and (Get-ErrorText $failure) -match 'Unexpected R60 identity') 'Format3 was not rejected at the package identity boundary.'
}
function Invoke-PackInputFixture([bool]$Separate) {
    $f=New-BuildInputFixture ('PackFlow'+[guid]::NewGuid().ToString('N')) $Separate
    $repo=Join-Path $f.Root 'Repository';$tools=Join-Path $repo 'Tools/LocalPlay'
    [void][IO.Directory]::CreateDirectory($tools)
    foreach($name in @('TrialCoreR60.ps1','PackTrialR60.ps1','StartTrialR60.ps1','EntryTrialR60.ps1','ArchiveFeed.py')){[IO.File]::Copy((Join-Path $suiteRoot $name),(Join-Path $tools $name))}
    $null=Write-CaseFile $repo 'Tools/ProjectEnvironment.ps1' 'function Initialize-AstralProjectEnvironment {param($RepositoryRoot)}'
    $null=Write-CaseFile $repo 'Tools/Naming/NonCsRewrite.ps1' 'function Resolve-NamePath {param($Path,[switch]$Executable);$Path}; function Get-NameChildItem {param($LiteralPath,$Filter,[switch]$File);Get-ChildItem -LiteralPath $LiteralPath -Filter $Filter -File:$File}'
    . (Join-Path $repo 'Tools/Naming/NonCsRewrite.ps1')
    $tables=New-SchemaProgress
    for($i=1;$i -le 38;$i++){
        $name=if($i -eq 38){'038BattleReplay.sql'}else{$i.ToString('D3')+'Fixture.sql'}
        $sql=if($i -eq 1){($tables.Keys|ForEach-Object {'CREATE TABLE '+$_+' (id INT);'}) -join "`n"}else{'-- fixture migration'}
        $null=Write-CaseFile $repo ('Server/Host/Foundation/Migrations/'+$name) $sql
    }
    foreach($name in @('battle_record','battle_replay_step')){$tables[$name]=@{rows=0;sha256=('d'*64)}}
    $tables['foundation_migrations']=@{rows=38;sha256=('e'*64)}
    $null=Write-CaseFile $repo '.artifacts/windows-r59/local/trial-identity.json' (@{version=59;baselineId=('9'*32);backendSha256=('a'*64)}|ConvertTo-Json)
    $proof=@{formatVersion=1;sourceVersion=59;targetSchemaVersion=38;oldBackendSha256=('a'*64);schema=('battle_record_'+('1'*32));oldEmbeddedMigrations=37;
        journal=@(Get-R60ExpectedJournal $repo);migrateNoop=$true;normalQueryPassed=$true;allTableDigestsUnchanged=$true;tableCount=76;before=$tables;after=$tables}
    $proofFile=Write-CaseFile $repo '.artifacts/hero-ui-followup/R60SchemaReview/OldCompatibility.json' ($proof|ConvertTo-Json -Depth 20)
    foreach($path in @('Tools/LocalPlay/LocalUpgrade.Process.ps1','Tools/LocalPlay/R53Upgrade.Data.ps1','Tools/LocalPlay/MySqlProcessIdentity.ps1',
        '.artifacts/windows-r38/server/Cutover.Common.ps1','.artifacts/windows-r38/server/Runtime.Common.ps1','.artifacts/windows-r38/server/DetachedHostLauncher.cs',
        '.artifacts/windows-r38/server/cutover-manifest.json','.artifacts/windows-r38/server/development.json','.tools/dotnet/dotnet.exe','.tools/python/cpython-3.12.12-windows-x86_64-none/python.exe')){$null=Write-CaseFile $repo $path 'Never executed fixture prerequisite'}
    foreach($name in @('AstralOath.exe','GameAssembly.dll','UnityCrashHandler64.exe','UnityPlayer.dll','baselib.dll')){$null=Write-CaseFile $f.Mother $name ('Fixture mother '+$name)}
    $null=Write-CaseFile $f.Mother 'AstralOath_Data/Resources/unity default resources' 'Fixture built-in resource'
    $publish=Join-Path $f.Root 'Publish'
    foreach($name in @('AstralOath.Server.exe','AstralOath.Server.dll','AstralOath.Server.deps.json','AstralOath.Server.runtimeconfig.json','AstralOath.Server.staticwebassets.endpoints.json',
        'AstralOath.Shared.dll','AstralOath.Battle.dll','Google.Protobuf.dll','Microsoft.Extensions.Hosting.WindowsServices.dll','MySqlConnector.dll','System.ServiceProcess.ServiceController.dll','web.config',
        'Inventory/TrainingEquipment.json','Summon/SummonBanners.json','runtimes/win/lib/net10.0/System.ServiceProcess.ServiceController.dll')){$null=Write-CaseFile $publish $name 'Fixture publish member'}
    # Only inspect/copy existing assembly bytes; no project service is started.
    foreach($name in @('AstralOath.Server.dll','AstralOath.Shared.dll','AstralOath.Battle.dll')){
        $real=Join-Path ([IO.Path]::GetFullPath((Join-Path $suiteRoot '../..'))) ('.artifacts/hero-ui-followup/ServerFinalPublish/'+$name)
        if(!(Test-Path -LiteralPath $real -PathType Leaf)){throw 'Real assembly-identity fixture input is missing; no renamed substitute DLL is allowed.'}
        [IO.File]::Copy($real,(Join-Path $publish $name),$true)
    }
    $release=Join-Path $f.Root 'SignedCurrent'
    $identity=@{archiveId=$f.ContentId;baselineId=$f.Baseline;platform='StandaloneWindows64';architecture='x64';presentationContract=1;presentationPackage='ReplayArchive';packageVersion='foundation-60'}
    $null=Write-CaseFile $release 'ReplayIdentity.json' ($identity|ConvertTo-Json -Compress)
    foreach($package in @('Foundation','ReplayArchive')){
        $source=Join-Path $f.Content "bundles/StandaloneWindows64/$package/foundation-60"
        foreach($file in @(($package+'.version'),($package+'_foundation-60.bytes'),($package+'_foundation-60.hash'),'fixture.bundle')){
            $text=if($file.EndsWith('.version')){'foundation-60'}else{'Actual fixture '+$package+' '+$file}
            $null=Write-CaseFile $source $file $text;$null=Write-CaseFile $release ('yooasset/'+$package+'/'+$file) $text
        }
    }
    $rsa=[Security.Cryptography.RSA]::Create(2048)
    try {
        $public=$rsa.ExportParameters($false)
        $trust=@{manifestUrl='http://127.0.0.1:5392/manifest.json';signatureUrl='http://127.0.0.1:5392/manifest.sig';modulus=[Convert]::ToBase64String($public.Modulus);exponent=[Convert]::ToBase64String($public.Exponent)}
        $null=Write-CaseFile $f.Mother 'AstralOath_Data/resources.assets' ($trust|ConvertTo-Json -Compress)
        $manifest=@{version=60;schemaVersion=3;protocolVersion=1;files=@(Get-R60Tree $release)}
        $manifestPath=Write-CaseFile $release 'manifest.json' ($manifest|ConvertTo-Json -Depth 10)
        [IO.File]::WriteAllBytes((Join-Path $release 'manifest.sig'),$rsa.SignData([IO.File]::ReadAllBytes($manifestPath),[Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pkcs1))
    } finally {$rsa.Dispose()}
    $trial=Join-Path $repo '.artifacts/windows-r60'
    $args=@{Action='Prepare';Repository=$repo;BuildRoot=$f.Mother;SignedRelease=$release;BackendPublish=$publish;BaselineId=$f.Baseline;TrialRoot=$trial;OldCompatibilityProof=$proofFile}
    if($Separate){$args.ContentBuildRoot=$f.Content}
    & (Join-Path $tools 'PackTrialR60.ps1') @args | Out-Null
    $pin=Read-R60Json (Join-Path $trial 'local/trial-identity.json')
    Assert-Case ($pin.formatVersion -eq 4 -and $pin.motherBuildId -ceq $f.MotherId -and $pin.buildId -ceq $f.ContentId -and $pin.separateContentBuild -eq $Separate) 'Real Prepare lost the distinct mother/current format4 identities.'
    Assert-Case ((Get-R60Hash (Join-Path $trial 'client/AstralOath.exe')) -ceq (Get-R60Hash (Join-Path $f.Mother 'AstralOath.exe'))) 'The shipping runtime did not come from the actual mother.'
    Assert-Case ((Get-R60Hash (Join-Path $trial 'release/ReplayIdentity.json')) -ceq (Get-R60Hash (Join-Path $release 'ReplayIdentity.json'))) 'The current signed identity did not survive real Prepare unchanged.'
    Assert-R60BuildProofs $trial $pin
    $args.Action='Verify';& (Join-Path $tools 'PackTrialR60.ps1') @args | Out-Null
}
Invoke-Case 'ActualPackPrepareAndVerifySeparateMother59Current60' {Invoke-PackInputFixture $true}
Invoke-Case 'ActualPackPrepareAndVerifySinglePlayer60' {Invoke-PackInputFixture $false}

# These functions deliberately shadow all native boundaries the startup path can use.
function Get-R60Journal {param($Repository,$Db);if($global:R60Case.Scenario -eq 'SchemaNotUpgraded'){return (New-SchemaJournal)[0..36]};New-SchemaJournal}
function Start-Process {param($FilePath,$ArgumentList,$WorkingDirectory,$Environment,$WindowStyle,[switch]$PassThru,$RedirectStandardOutput,$RedirectStandardError)
    if($FilePath.EndsWith('dotnet.exe') -and (!$Environment.ConnectionStrings__MySql -or $Environment.ConnectionStrings__MySql -notmatch 'Database=astraloath_uid_20261128')){throw 'fixture valid database connection was lost at the environment boundary'}
    if($FilePath.EndsWith('dotnet.exe') -and $Environment.BattleReplay__PresentationArchiveId -cne ('3'*32)){throw 'fixture replay archive launch identity missing'}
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
function Write-R60Json {param($Path,$Value);if($global:R60Case.Scenario -eq 'ReceiptFailure' -or ($global:R60Case.Scenario -eq 'FeedReceiptFailure' -and [IO.Path]::GetFileName($Path) -ceq 'isolated-feed.json') -or ($global:R60Case.Scenario -eq 'ConfigReceiptFailure' -and [IO.Path]::GetFileName($Path) -ceq 'HostConfig.json')){throw 'fixture receipt write failed'};$global:R60Case.Writes[[IO.Path]::GetFileName($Path)]=$Value;[IO.File]::WriteAllText($Path,($Value|ConvertTo-Json -Depth 30))}
function Wait-R60Ready {param($Process,$Port,$Check);if($global:R60Case.Scenario -eq 'StartupSuccess' -or ($global:R60Case.Scenario -eq 'FeedReceiptFailure' -and $Port -eq 7852)){return};throw 'fixture readiness failed before listening'}
function Test-R60Online {param($Trial,$Pin,$Repository);if($global:R60Case.Scenario -eq 'StartupSuccess'){return [pscustomobject]@{hostPid=71;feedPid=72}};throw 'fixture online check must not reach a real endpoint'}
function Invoke-RestMethod {throw 'Real HTTP is forbidden in this fixture'}
function Invoke-WebRequest {throw 'Real HTTP is forbidden in this fixture'}
function Get-CimInstance {param($ClassName,$Filter,$ErrorAction);$number=[int]($Filter -replace '\D','');if(!$global:R60Case.Lookup.ContainsKey($number)){return $null};[pscustomobject]@{CommandLine=$global:R60Case.Lookup[$number].CommandLine}}
function Set-Acl {}
function Get-Acl {[pscustomobject]@{AreAccessRulesProtected=$true}}

foreach($scenario in @('FeedReceiptFailure','SchemaNotUpgraded','ConfigReceiptFailure','ReceiptFailure','HostTimeout','FeedFailure','ReuseTicks','ReusePath','StartupSuccess')) {
    Invoke-Case ('Startup'+$scenario) {
        $root=New-CaseRoot $scenario
        $null=Write-CaseFile $root '.artifacts/identity-social-followup/server/test-connection.txt' 'Server=127.0.0.1;Port=3307;Database=astraloath_uid_20261128'
        $null=Write-CaseFile $root '.artifacts/windows-r38/server/Cutover.Common.ps1' '# no side effects'
        $null=Write-CaseFile $root '.artifacts/windows-r38/server/Runtime.Common.ps1' 'function Get-R38RuntimeContext {[pscustomobject]@{Output=""}}; function Ensure-R38RuntimeMySql {param($Context,$BootId)}'
        $feedScript=Write-CaseFile $root 'Trial/local/ArchiveFeed.py' 'fixture archive-feed source'
        $feedTrust=Write-CaseFile $root 'Trial/local/FeedTrust.json' 'fixture public trust bytes'
        $global:R60Case=@{Scenario=$scenario;Starts=0;Created=[Collections.Generic.List[object]]::new();Lookup=@{};Listeners=@{};Writes=@{};PortStops=[Collections.Generic.List[int]]::new();Existing=(New-FakeProcess 900 (Join-Path $root 'Existing.exe'))}
        $failure=$null
        $pin=[pscustomobject]@{version=60;schemaVersion=38;sourceSchemaVersion=37;expectedJournal=(New-SchemaJournal);appVersion='0.2.0';baselineId=('2'*32);buildId=('3'*32);backendSha256=('a'*64);manifestSha256=('b'*64);gameUrl='http://fixture.invalid';realmId='fixture';feedScriptSha256=(Get-FileHash -LiteralPath $feedScript).Hash.ToLowerInvariant();feedTrustSha256=(Get-FileHash -LiteralPath $feedTrust).Hash.ToLowerInvariant()}
        try{$null=Start-R60Services (Join-Path $root 'Trial') $pin $root}catch{$failure=$_}
        if($scenario -eq 'StartupSuccess'){
            Assert-Case ($null -eq $failure) ('Valid startup failed inside the fixture: '+(Get-ErrorText $failure))
            Assert-Case ($global:R60Case.Starts -eq 2 -and @($global:R60Case.Created|Where-Object Killed).Count -eq 0) 'Successful startup did not retain exactly its two children.'
            Assert-Case $global:R60Case.Writes.ContainsKey('ServiceState.json') 'Normal startup did not persist the current process identities for later rollback.'
            Assert-Case (@($global:R60Case.Writes['ServiceState.json'].processes).Count -eq 2) 'Current service state did not record both roles.'
            $config=$global:R60Case.Writes['HostConfig.json'];$service=$global:R60Case.Writes['ServiceState.json']
            Assert-Case ($service.formatVersion -eq 2 -and $service.schemaVersion -eq 38 -and $service.hostConfigSha256 -ceq $config.sha256 -and $config.settings.BattleReplay__PresentationArchiveId -ceq ('3'*32)) 'Current process/config receipt lost its replay archive contract.'
            Assert-Case (!$config.settings.Contains('ConnectionStrings__MySql')) 'The public host configuration receipt leaked its database connection.'
            $receiptPath=Join-Path $root 'Trial/local/runtime/isolated-feed.json';$original=[IO.File]::ReadAllText($receiptPath)
            Assert-Case ((Get-R60Process 5392 (Join-Path $root 'Trial') $pin $root).Id -eq 72) 'A legitimate exact feed process was rejected.'
            foreach($field in @('pid','startUtcTicks','executable','commandPattern','launchHash')){
                $bad=$original|ConvertFrom-Json
                if($field -eq 'pid'){$bad.$field=999}elseif($field -eq 'startUtcTicks'){$bad.$field=([long]$bad.$field+1).ToString()}else{$bad.$field='changed'}
                [IO.File]::WriteAllText($receiptPath,($bad|ConvertTo-Json));$rejected=$null
                try{$null=Get-R60Process 5392 (Join-Path $root 'Trial') $pin $root}catch{$rejected=$_}
                Assert-Case ($null -ne $rejected) ('Tampered feed process evidence was accepted: '+$field)
            }
            [IO.File]::WriteAllText($receiptPath,$original)
            $command=$global:R60Case.Lookup[72].CommandLine;$global:R60Case.Lookup[72].CommandLine+=' --unowned'
            $rejected=$null;try{$null=Get-R60Process 5392 (Join-Path $root 'Trial') $pin $root}catch{$rejected=$_}
            Assert-Case ($null -ne $rejected -and @($global:R60Case.Created|Where-Object Killed).Count -eq 0) 'A changed feed command was accepted or a mere validation killed a process.'
            $global:R60Case.Lookup[72].CommandLine=$command
            return
        }
        Assert-Case ($null -ne $failure) 'The injected startup failure was not propagated.'
        if($scenario -eq 'SchemaNotUpgraded'){Assert-Case ($global:R60Case.Starts -eq 0) 'Normal launcher started a host before the explicit schema38 migration.';return}
        $expectedStarts=if($scenario -eq 'FeedReceiptFailure'){2}else{1}
        Assert-Case ($global:R60Case.Starts -eq $expectedStarts) ('Fixture did not cross the actual Start-Process boundary exactly once: '+(Get-ErrorText $failure))
        $created=$global:R60Case.Created[$expectedStarts-1]
        if($scenario -in @('ReuseTicks','ReusePath')) {
            Assert-Case (!$global:R60Case.Lookup[$created.Id].Killed) 'PID reuse killed a different process.'
            Assert-Case ((Get-ErrorText $failure) -match 'ownership|identity|reused|changed') 'Changed process identity was not reported as a cleanup failure.'
        } else {
            Assert-Case $created.Killed 'The exact child created by this invocation leaked while not listening or before receipt publication.'
            Assert-Case $created.Waited 'The exact owned child was not awaited after termination.'
        }
        if($scenario -eq 'FeedReceiptFailure'){Assert-Case (@($global:R60Case.Created|Where-Object Killed).Count -eq 2) 'Feed receipt failure leaked the already-started owned host.'}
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
function Get-R60Process($Port,$Trial,$Pin,$Repository){Get-UpgradeProcess $Port $Trial}
function Get-R60Hash($Path){(Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()}
function Read-R60Json($Path){Get-Content -LiteralPath $Path -Raw|ConvertFrom-Json -Depth 100}
function Join-R60Path($Root,$Relative){Join-Path $Root $Relative}
function Get-R60NameHelper($Root){Join-Path $Root 'Tools/Naming/NameHelper.ps1'}
function Get-R60Journal($Repository,$Db){
    $schema=if($Db -ceq 'fixture_only' -or $Db -ceq 'astraloath_uid_20261128'){$global:R60Switch.MainSchema}else{$global:R60Switch.RehearsalSchema}
    $rows=@($global:R60Switch.NewPin.expectedJournal|Select-Object -First $schema)
    if(($global:R60Switch.Scenario -eq 'PreflightJournalChange') -or ($Db -cne 'fixture_only' -and $Db -cne 'astraloath_uid_20261128' -and $schema -eq 38 -and $global:R60Switch.Scenario -eq 'RehearsalJournalChanged') -or ($Db -ceq 'fixture_only' -and $schema -eq 38 -and $global:R60Switch.Scenario -eq 'MainJournalChanged')){$rows[0]='001Fixture.sql'+"`t"+('F'*64)}
    $rows
}
function Get-R60Progress($Repository,$Db){
    $isMain=$Db -ceq 'fixture_only';$map=New-SchemaProgress
    $global:R60Switch.ProgressReads++
    if(($isMain -and $global:R60Switch.MainSchema -eq 38) -or (!$isMain -and $global:R60Switch.RehearsalSchema -eq 38)){foreach($n in @('battle_record','battle_replay_step')){$map[$n]=@{rows=0;sha256=('d'*64)}}}
    if($isMain -and $global:R60Switch.Scenario -in @('ReplayRows','ReplayDataLost')){
        $map['battle_record']=@{rows=4;sha256=('d'*64)};$map['battle_replay_step']=@{rows=9;sha256=('e'*64)}
        if($global:R60Switch.Scenario -eq 'ReplayDataLost' -and $global:R60Switch.ProgressReads -gt 1){$map['battle_replay_step']=@{rows=0;sha256=('f'*64)}}
    }
    if(!$isMain -and $global:R60Switch.Scenario -eq 'RehearsalOldDataChanged'){$map['arena_tower_battle']=@{rows=1;sha256=('e'*64)}}
    if(!$isMain -and $global:R60Switch.RehearsalSchema -eq 38 -and $global:R60Switch.Scenario -eq 'RehearsalReplayNotEmpty'){$map['battle_record']=@{rows=1;sha256=('e'*64)}}
    if(!$isMain -and $global:R60Switch.OldMigrations -gt 0 -and $global:R60Switch.Scenario -eq 'OldNoopChangedData'){$map['merurin_attendance_claim']=@{rows=0;sha256=('e'*64)}}
    if($isMain -and $global:R60Switch.RehearsalSchema -eq 38 -and $global:R60Switch.Scenario -eq 'MainDataChangedBeforeMigration'){$map['merurin_attendance_claim']=@{rows=0;sha256=('e'*64)}}
    if($isMain -and $global:R60Switch.MainSchema -eq 38 -and $global:R60Switch.Scenario -eq 'MainMigrationChangedData'){$map['arena_tower_battle']=@{rows=1;sha256=('e'*64)}}
    $map
}
function Assert-R60Package($Trial,$Repository){if($global:R60Switch.Scenario -in @('DamagedTarget','MissingTarget')){throw 'fixture target package is damaged or missing'};if($global:R60Switch.Scenario -eq 'PreflightCompatibilityMissing'){throw 'fixture compatibility proof missing'};$global:R60Switch.NewPin}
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
    if($global:R60Switch.Scenario -in @('RecoveryFailure','TargetStartupFailure')){throw 'fixture R60 recovery start failed'}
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
    if($Root -ceq $global:R60Switch.NewRoot){return $global:R60Switch.Lookup[(Get-UpgradeListener $Port)]}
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
function Backup-R53Existing($Label,$Count){$global:R60Switch.Backups++;[pscustomobject]@{onlineBackup='fixture.dpapi';plaintextSha256=('f'*64)}}
function Restore-R53Rehearsal($Backup){$global:R60Switch.Restores++;'astraloath_r53_rehearsal_111111111111'}
function Invoke-R53Migration($Db){
    if($upgradeDll -like '*windows-r59*'){$global:R60Switch.OldMigrations++;return}
    if($Db -ceq 'fixture_only'){
        $global:R60Switch.MainMigrations++
        if($global:R60Switch.Scenario -eq 'MainMigrationFailure'){throw 'fixture main migration failed'}
        $global:R60Switch.MainSchema=38
    }else{$global:R60Switch.RehearsalMigrations++;$global:R60Switch.RehearsalSchema=38}
}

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

foreach($scenario in @('PreflightSuccess','PreflightJournalChange','PreflightCompatibilityMissing','ActivateSuccess','RehearsalOldDataChanged','RehearsalReplayNotEmpty','RehearsalJournalChanged','OldNoopChangedData','MainDataChangedBeforeMigration','MainMigrationFailure','MainMigrationChangedData','MainJournalChanged','TargetStartupFailure','HostAbsent','FeedAbsent','BothAbsent','UnknownPort','OldHostFailure','OldFeedFailure','StateFailure','RecoveryFailure','DamagedTarget','MissingTarget','TargetPidReused','TargetPathChanged','TargetCommandChanged','TargetExited','RestartedTarget','RestartReceiptTampered','ConfigReceiptTampered','ReplayRows','ReplayDataLost')) {
    Invoke-Case ('Cutover'+$scenario) {
        $mode=if($scenario.StartsWith('Preflight')){'Preflight'}elseif($scenario -in @('ActivateSuccess','RehearsalOldDataChanged','RehearsalReplayNotEmpty','RehearsalJournalChanged','OldNoopChangedData','MainDataChangedBeforeMigration','MainMigrationFailure','MainMigrationChangedData','MainJournalChanged','TargetStartupFailure')){'Activate'}else{'Rollback'}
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
        $targetPin=[pscustomobject]@{version=60;schemaVersion=38;sourceSchemaVersion=37;appVersion='0.2.0';baselineId=('2'*32);buildId=('3'*32);realmId='undying-memory';gameUrl='http://127.0.0.1:7852';feedUrl='http://127.0.0.1:5392';backendSha256=(Get-FileHash -LiteralPath $targetDll).Hash.ToLowerInvariant();sharedSha256=('b'*64);battleSha256=('c'*64);manifestSha256=('d'*64);signatureSha256=('e'*64);feedScriptSha256=('f'*64);feedTrustSha256=('1'*64)}
        $lookup=@{};$processRecords=@(foreach($port in @(7852,5392)){
            $number=if($port -eq 7852){101}else{102}
            $executable=if($port -eq 7852){Join-Path $root '.tools/dotnet/dotnet.exe'}else{Join-Path $root '.tools/python/cpython-3.12.12-windows-x86_64-none/python.exe'}
            $pattern=if($port -eq 7852){'"?'+[regex]::Escape((Join-Path $next 'backend/AstralOath.Server.dll'))+'"?\s*$'}else{Get-R60FeedPattern $next $root}
            $launchHash=if($port -eq 7852){$targetPin.backendSha256}else{Get-R60FeedLaunchHash $targetPin}
            $process=New-FakeProcess $number $executable
            $process|Add-Member NoteProperty Port $port;$process|Add-Member NoteProperty OwnerRoot $next
            $process.CommandLine=if($port -eq 7852){'"'+$executable+'" "'+(Join-Path $next 'backend/AstralOath.Server.dll')+'"'}else{'"'+$executable+'" '+((Get-R60FeedArguments $next $root) -join ' ')}
            $lookup[$number]=$process
            [pscustomobject]@{pid=$number;port=$port;startUtcTicks=[string]$process.StartTime.Ticks;executable=$executable;commandPattern=$pattern;launchHash=$launchHash}
        })
        $journal=@(for($i=1;$i -le 38;$i++){$leaf=if($i -eq 38){'038BattleReplay.sql'}else{$i.ToString('D3')+'Fixture.sql'};$file=Write-CaseFile $root ('Server/Host/Foundation/Migrations/'+$leaf) 'SELECT 1;';$hash=(Get-FileHash -LiteralPath $file).Hash;"$leaf`t$hash"})
        $targetPin|Add-Member NoteProperty expectedJournal $journal
        $targetPin|Add-Member NoteProperty originalTables @((New-SchemaProgress).Keys)
        $stateFile=Write-CaseFile $root '.artifacts/arena-r60/private/upgrade/CutoverState.json' (@{formatVersion=3;status='active';version=60;sourceVersion=59;schemaVersion=38;sourceSchemaVersion=37;baselineId=('2'*32);sourceEntryHash=$sourceHash;newEntryHash=(Get-FileHash -LiteralPath $redirect).Hash.ToLowerInvariant();target=$targetPin;processes=$processRecords}|ConvertTo-Json -Depth 20)
        $global:R60Switch=@{Scenario=$scenario;OldRoot=$old;NewRoot=$next;NewPin=$targetPin;OldPin=[pscustomobject]$oldPin;Lookup=$lookup;
            Ports=@{7852=$next;5392=$next};NewPids=@{7852=101;5392=102};OldStarts=0;TargetStarts=0;TargetChecks=0;StateWrites=0;Stops=[Collections.Generic.List[string]]::new();EntryWrites=[Collections.Generic.List[string]]::new();Journal=$journal;MainSchema=38;RehearsalSchema=37;MainMigrations=0;RehearsalMigrations=0;OldMigrations=0;Backups=0;Restores=0;ProgressReads=0}
        if($mode -ne 'Rollback'){
            $global:R60Switch.Ports[7852]=$old;$global:R60Switch.Ports[5392]=$old
            $global:R60Switch.MainSchema=37;$global:R60Switch.Journal=$journal[0..36]
            [IO.File]::WriteAllText($entry,'source entry');[IO.File]::Delete($saved);[IO.File]::Delete((Join-Path $root '.artifacts/arena-r60/private/upgrade/TargetEntry.ps1'));[IO.File]::Delete($stateFile)
        }
        if($scenario -eq 'PreflightJournalChange'){$global:R60Switch.Journal[0]=$global:R60Switch.Journal[0].Replace('SELECT','BAD');$global:R60Switch.Journal[0]='001Fixture.sql'+"`t"+('F'*64)}
        if($scenario -in @('HostAbsent','BothAbsent')){$global:R60Switch.Ports[7852]=''}
        if($scenario -in @('FeedAbsent','BothAbsent')){$global:R60Switch.Ports[5392]=''}
        if($scenario -eq 'UnknownPort'){$global:R60Switch.Ports[5392]='unowned fixture'}
        if($scenario -eq 'DamagedTarget'){[IO.File]::WriteAllText($targetDll,'corrupted after activation')}
        if($scenario -eq 'MissingTarget'){[IO.File]::Delete($targetDll);[IO.File]::Delete($redirect)}
        if($scenario -eq 'TargetPidReused'){$lookup[101].StartTime=$lookup[101].StartTime.AddTicks(1)}
        if($scenario -eq 'TargetPathChanged'){$lookup[101].Path+='Other'}
        if($scenario -eq 'TargetCommandChanged'){$lookup[101].CommandLine+=' --unexpected'}
        if($scenario -eq 'TargetExited'){$lookup.Remove(101);$global:R60Switch.Ports[7852]=''}
        if($scenario -in @('RestartedTarget','RestartReceiptTampered','ConfigReceiptTampered')){
            $runtimeRecords=@(foreach($record in $processRecords){
                $copy=$record|Select-Object *;$oldProcess=$lookup[$copy.pid];$number=[int]$copy.pid+10
                $process=New-FakeProcess $number $copy.executable ($oldProcess.StartTime.Ticks+20)
                $process|Add-Member NoteProperty Port $copy.port;$process|Add-Member NoteProperty OwnerRoot $next;$process.CommandLine=$oldProcess.CommandLine
                $lookup.Remove([int]$copy.pid);$lookup[$number]=$process;$global:R60Switch.NewPids[[int]$copy.port]=$number
                $copy.pid=$number;$copy.startUtcTicks=[string]$process.StartTime.Ticks;$copy
            })
            $receipt=@{formatVersion=2;version=60;schemaVersion=38;hostConfigSha256=(Get-R60HostConfigHash $targetPin);appVersion=$targetPin.appVersion;baselineId=$targetPin.baselineId;buildId=$targetPin.buildId;backendSha256=$targetPin.backendSha256;manifestSha256=$targetPin.manifestSha256;feedLaunchHash=(Get-R60FeedLaunchHash $targetPin);processes=$runtimeRecords}
            if($scenario -eq 'ConfigReceiptTampered'){$receipt.hostConfigSha256='f'*64}
            if($scenario -eq 'RestartReceiptTampered'){$receipt.backendSha256='f'*64}
            $null=Write-CaseFile $next 'local/runtime/ServiceState.json' ($receipt|ConvertTo-Json -Depth 20)
        }
        $failure=$null
        try{& (Join-Path $code 'SwitchTrialR60.ps1') -Mode $mode -Repository $root -ExpectedEntryHash $sourceHash | Out-Null}catch{$failure=$_}
        if($mode -eq 'Preflight'){
            Assert-Case (($null -eq $failure) -eq ($scenario -eq 'PreflightSuccess')) ('Preflight journal/proof guard mismatch: '+(Get-ErrorText $failure))
            Assert-Case ($global:R60Switch.Stops.Count -eq 0 -and $global:R60Switch.Backups -eq 0 -and $global:R60Switch.MainMigrations -eq 0 -and $global:R60Switch.EntryWrites.Count -eq 0) 'Read-only preflight mutated service/DB/entry.'
            return
        }
        if($mode -eq 'Activate'){
            if($scenario -eq 'ActivateSuccess'){
                Assert-Case ($null -eq $failure) ('Valid rehearsed upgrade failed: '+(Get-ErrorText $failure))
                Assert-Case ($global:R60Switch.MainMigrations -eq 1 -and $global:R60Switch.RehearsalMigrations -eq 1 -and $global:R60Switch.OldMigrations -eq 1 -and $global:R60Switch.Backups -eq 1 -and $global:R60Switch.Restores -eq 1) 'The upgrade skipped/repeated rehearsal, old-DLL noop or main migration.'
                $written=Get-Content -Raw $stateFile|ConvertFrom-Json
                Assert-Case ($written.formatVersion -eq 3 -and $written.status -ceq 'active' -and $written.mainMigrateInvoked -and $written.schemaVersion -eq 38) 'Active state did not attest the actual migration.'
                $backupState=Get-Content -Raw (Join-Path $root '.artifacts/arena-r60/private/upgrade/BackupState.json')|ConvertFrom-Json
                Assert-Case ($backupState.formatVersion -eq 1 -and $backupState.sourceSchemaVersion -eq 37 -and $backupState.originalTables.Count -eq 73 -and $backupState.sourceJournal.Count -eq 37 -and $backupState.plaintextSha256 -ceq ('f'*64)) 'Private source backup receipt omitted its explicit version, original table/journal identities or digest.'
            }else{
                Assert-Case ($null -ne $failure) 'Injected unsafe schema transition succeeded.'
                $expectedMain=if($scenario -in @('MainMigrationFailure','MainMigrationChangedData','MainJournalChanged','TargetStartupFailure')){1}else{0}
                Assert-Case ($global:R60Switch.MainMigrations -eq $expectedMain) ('Main migration ran before successful rehearsal or was repeated: '+(Get-ErrorText $failure))
                Assert-Case ($global:R60Switch.OldStarts -eq 1 -and $global:R60Switch.Ports[7852] -ceq $old -and [IO.File]::ReadAllText($entry) -ceq 'source entry') 'Failed activation did not restore old service/entry.'
            }
            return
        }
        if($scenario -in @('UnknownPort','TargetPidReused','TargetPathChanged','TargetCommandChanged','RestartReceiptTampered','ConfigReceiptTampered')) {
            Assert-Case ($null -ne $failure) 'An unknown listener was accepted.'
            Assert-Case ($global:R60Switch.Stops.Count -eq 0 -and $global:R60Switch.EntryWrites.Count -eq 0) 'Unknown listener caused a stop/entry mutation.'
            Assert-Case (@($lookup.Values|Where-Object Killed).Count -eq 0) 'Invalid recorded ownership killed a process before all roles were validated.'
        } elseif($scenario -in @('HostAbsent','FeedAbsent','BothAbsent','DamagedTarget','MissingTarget','TargetExited','RestartedTarget','ReplayRows')) {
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
