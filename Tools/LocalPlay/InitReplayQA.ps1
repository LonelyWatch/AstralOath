#requires -Version 7.4
[CmdletBinding()]
param(
    [ValidateSet('Initialize','Final','Stop')][string]$Mode='Initialize',
    [string]$Publish,[string]$SeedRelease,[string]$FinalRelease,[string]$VerificationKey,[string]$Output,
    [string]$RuntimeConnectionFile,[string]$AdminFile,[string]$MySql,[string]$DotNet
)
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
$script:ReplayQaRoot=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))

function Assert-ReplayQaPath([string]$Path) {
    if([string]::IsNullOrWhiteSpace($Path) -or $Path -match '[\x00-\x1f]'){throw 'QA_PATH_INVALID'}
    $resolved=[IO.Path]::GetFullPath($Path)
    $part=$resolved
    while($part){
        if(Test-Path -LiteralPath $part){
            if(((Get-Item -LiteralPath $part -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0){throw 'QA_LINKED_PATH_REFUSED'}
        }
        $parent=[IO.Directory]::GetParent($part);$part=if($parent){$parent.FullName}else{''}
    }
    return $resolved
}
function Assert-ReplayQaOutput([string]$Path,[switch]$RequireNew) {
    $resolved=Assert-ReplayQaPath $Path
    $roots=@((Join-Path $script:ReplayQaRoot '.artifacts/battle-record-review'),'D:/AstralOathData/ReplayQa')
    $allowed=$false
    foreach($candidate in $roots){
        $prefix=[IO.Path]::GetFullPath($candidate).TrimEnd('\','/')+[IO.Path]::DirectorySeparatorChar
        if($resolved.StartsWith($prefix,[StringComparison]::OrdinalIgnoreCase)){$allowed=$true}
    }
    if(!$allowed -or ($RequireNew -and (Test-Path -LiteralPath $resolved))){throw 'QA_OUTPUT_NOT_NEW_OR_OUTSIDE_SCOPE'}
}
function Assert-ReplayQaTarget([string]$DatabaseName,[int]$Port=7855,[string]$BindAddress='127.0.0.1') {
    if($DatabaseName -cnotmatch '^replay_qa_[a-f0-9]{32}$' -or $Port -ne 7855 -or $BindAddress -cne '127.0.0.1'){
        throw 'QA_ISOLATED_TARGET_REQUIRED'
    }
}
function New-ReplayQaCreateSql([string]$DatabaseName) {
    Assert-ReplayQaTarget $DatabaseName
    return 'CREATE DATABASE `'+$DatabaseName+'` CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci'
}
function Read-ReplayQaJson([string]$Path,[long]$Maximum=1048576) {
    $resolved=Assert-ReplayQaPath $Path
    if(!(Test-Path -LiteralPath $resolved -PathType Leaf) -or (Get-Item -LiteralPath $resolved).Length -gt $Maximum){throw 'QA_JSON_FILE_INVALID'}
    return [IO.File]::ReadAllText($resolved) | ConvertFrom-Json -AsHashtable
}
function Get-ReplayQaHash([string]$Path) {
    return (Get-FileHash -LiteralPath (Assert-ReplayQaPath $Path) -Algorithm SHA256).Hash.ToLowerInvariant()
}
function Get-ReplayQaPublishSeal([string]$Publish) {
    $root=Assert-ReplayQaPath $Publish
    if(!(Test-Path -LiteralPath $root -PathType Container)){throw 'QA_PUBLISH_MISSING'}
    $items=@(Get-ChildItem -LiteralPath $root -Force -Recurse)
    if(@($items | Where-Object {($_.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0}).Count){throw 'QA_LINKED_PUBLISH_REFUSED'}
    $byPath=@{}
    foreach($file in $items | Where-Object {!$_.PSIsContainer}){
        $relative=[IO.Path]::GetRelativePath($root,$file.FullName).Replace('\','/')
        $byPath[$relative]=@{path=$relative;size=$file.Length;sha256=(Get-ReplayQaHash $file.FullName)}
    }
    if(!$byPath.Count -or $byPath.Count -gt 4096){throw 'QA_PUBLISH_FILE_SET_INVALID'}
    $paths=[string[]]@($byPath.Keys);[Array]::Sort($paths,[StringComparer]::Ordinal)
    foreach($relative in $paths){Write-Output $byPath[$relative]}
}
function Assert-ReplayQaPublish([string]$Publish,$Expected) {
    $actual=@(Get-ReplayQaPublishSeal $Publish);$frozen=@($Expected)
    if(!$frozen.Count -or $actual.Count -ne $frozen.Count){throw 'QA_PUBLISH_FILE_SET_CHANGED'}
    for($index=0;$index -lt $actual.Count;$index++){
        foreach($field in @('path','size','sha256')){
            if($actual[$index][$field] -cne $frozen[$index][$field]){throw 'QA_PUBLISH_BYTES_CHANGED'}
        }
    }
}
function Write-ReplayQaJson([string]$Path,$Value) {
    [IO.File]::WriteAllText((Assert-ReplayQaPath $Path),($Value | ConvertTo-Json -Depth 20)+"`n",[Text.UTF8Encoding]::new($false))
}
function Get-ReplayQaRelease([string]$Release,[int]$Version) {
    $root=Assert-ReplayQaPath $Release
    $manifest=Read-ReplayQaJson (Join-Path $root 'manifest.json')
    $identityPath=Join-Path $root 'ReplayIdentity.json'
    $identity=Read-ReplayQaJson $identityPath 16384
    if($manifest.version -ne $Version -or $manifest.protocolVersion -ne 1 -or $manifest.schemaVersion -ne 3 -or
       $identity.archiveId -cnotmatch '^[a-f0-9]{32}$' -or $identity.baselineId -cnotmatch '^[a-f0-9]{32}$' -or
       $identity.platform -cne 'StandaloneWindows64' -or $identity.architecture -cne 'x64' -or
       $identity.presentationContract -ne 1 -or $identity.presentationPackage -cne 'ReplayArchive' -or
       $identity.packageVersion -cne "foundation-$Version"){throw 'QA_RELEASE_IDENTITY_INVALID'}
    $entry=@($manifest.files | Where-Object {$_.path -ceq 'ReplayIdentity.json'})
    if($entry.Count -ne 1 -or $entry[0].sha256 -cne (Get-ReplayQaHash $identityPath) -or
       $entry[0].size -ne (Get-Item -LiteralPath $identityPath).Length){throw 'QA_IDENTITY_OUTSIDE_SIGNED_HASH_CLOSURE'}
    foreach($package in @('Foundation','ReplayArchive')){
        if(!@($manifest.files | Where-Object {$_.path.StartsWith("yooasset/$package/",[StringComparison]::Ordinal)}).Count){throw 'QA_RELEASE_PACKAGE_MISSING'}
    }
    return @{root=$root;archiveId=$identity.archiveId;baselineId=$identity.baselineId;
        manifestSha256=(Get-ReplayQaHash (Join-Path $root 'manifest.json'));identitySha256=(Get-ReplayQaHash $identityPath)}
}
function Get-ReplayQaReleasePair([string]$Seed,[string]$Final) {
    $a=Get-ReplayQaRelease $Seed 59;$b=Get-ReplayQaRelease $Final 60
    if($a.baselineId -cne $b.baselineId -or $a.archiveId -ceq $b.archiveId){throw 'QA_SEED_FINAL_MOTHER_MISMATCH'}
    return @{seedArchive=$a.archiveId;finalArchive=$b.archiveId;baselineId=$a.baselineId;
        seedRelease=$a.root;finalRelease=$b.root;seedManifestSha256=$a.manifestSha256;finalManifestSha256=$b.manifestSha256;
        seedIdentitySha256=$a.identitySha256;finalIdentitySha256=$b.identitySha256}
}
function Get-ReplayQaVerifiedPair([string]$Seed,[string]$Final,[string]$Key) {
    $before=Get-ReplayQaReleasePair $Seed $Final
    Invoke-ReplayQaReleaseVerify $before.seedRelease $Key
    Invoke-ReplayQaReleaseVerify $before.finalRelease $Key
    $after=Get-ReplayQaReleasePair $Seed $Final
    foreach($name in $before.Keys){
        if($before[$name] -cne $after[$name]){throw 'QA_RELEASE_CHANGED_DURING_VERIFY'}
    }
    return $after
}
function New-ReplayQaSettings([string]$RuntimeConnection,$AdminValues,[string]$DatabaseName,[string]$ArchiveId,[string]$DotNetPath) {
    Assert-ReplayQaTarget $DatabaseName
    if($ArchiveId -cnotmatch '^[a-f0-9]{32}$'){throw 'QA_ARCHIVE_ID_INVALID'}
    try{$connection=[Data.Common.DbConnectionStringBuilder]::new();$connection.set_ConnectionString($RuntimeConnection)}catch{throw 'QA_RUNTIME_CONNECTION_INVALID'}
    $hasHost=$false
    foreach($name in @('server','host','data source','datasource','address','addr','network address')){
        if($connection.ContainsKey($name)){$hasHost=$true;if([string]$connection.get_Item($name) -cne '127.0.0.1'){throw 'QA_MYSQL_LOOPBACK_REQUIRED'}}
    }
    if(!$hasHost -or !$connection.ContainsKey('port') -or [string]$connection.get_Item('port') -cne '3307'){throw 'QA_MYSQL_LOOPBACK_REQUIRED'}
    if(!$AdminValues.user -or !$AdminValues.password -or $AdminValues.user -cnotmatch '^[A-Za-z0-9_]+$' -or
       $AdminValues.password -cnotmatch '^[A-Za-z0-9_!@%+=:.,/-]+$'){throw 'QA_ADMIN_CNF_UNSUPPORTED_FORMAT'}
    foreach($name in @('connection protocol','protocol','connectionprotocol')){
        if($connection.ContainsKey($name) -and [string]$connection.get_Item($name) -notmatch '^(tcp|sockets?)$'){throw 'QA_MYSQL_TCP_REQUIRED'}
    }
    # Rebuild only canonical local identity. Generic parsing retains aliases/unknown fields,
    # which must never reinterpret the target when MySqlConnector later parses the string.
    $connection.Clear()
    $connection.set_Item('Server','127.0.0.1');$connection.set_Item('Port','3307');$connection.set_Item('Database',$DatabaseName)
    $connection.set_Item('User ID',$AdminValues.user);$connection.set_Item('Password',$AdminValues.password)
    return [ordered]@{Server__Port='7855';Server__BindAddress='127.0.0.1';Server__UseHttps='false';Server__CertificatePath='';
        ConnectionStrings__MySql=$connection.get_ConnectionString();BattleReplay__PresentationArchiveId=$ArchiveId;
        ASPNETCORE_ENVIRONMENT='Development';DOTNET_ENVIRONMENT='Development';Entry__AllowLegacyArenaGuests='true';
        Entry__MinimumAppVersion='0.2.0';Logging__LogLevel__Default='Warning';DOTNET_ROOT=(Split-Path $DotNetPath)}
}
function New-ReplayQaPrivate([string]$Path) {
    $resolved=Assert-ReplayQaPath $Path
    [void][IO.Directory]::CreateDirectory($resolved)
    $user=[Security.Principal.WindowsIdentity]::GetCurrent().User
    $acl=[Security.AccessControl.DirectorySecurity]::new();$acl.SetAccessRuleProtection($true,$false);$acl.SetOwner($user)
    foreach($sid in @($user,[Security.Principal.SecurityIdentifier]::new('S-1-5-18'))){
        $rule=[Security.AccessControl.FileSystemAccessRule]::new($sid,[Security.AccessControl.FileSystemRights]::FullControl,
            [Security.AccessControl.InheritanceFlags]'ContainerInherit,ObjectInherit',[Security.AccessControl.PropagationFlags]::None,
            [Security.AccessControl.AccessControlType]::Allow)
        $acl.AddAccessRule($rule)
    }
    Set-Acl -LiteralPath $resolved -AclObject $acl
}
function Assert-ReplayQaOwner($Recorded,$Observed,[int]$Listener) {
    if(!$Observed -or [int]$Recorded.pid -le 0 -or [string]$Recorded.startUtcTicks -cnotmatch '^[0-9]{15,19}$' -or
       [int]$Recorded.pid -ne [int]$Observed.pid -or [string]$Recorded.startUtcTicks -cne [string]$Observed.startUtcTicks -or
       ![string]::Equals($Recorded.executable,$Observed.executable,[StringComparison]::OrdinalIgnoreCase) -or
       ($Listener -ne 0 -and $Listener -ne [int]$Recorded.pid)){throw 'QA_PROCESS_OWNERSHIP_MISMATCH'}
    $suffix=if($Recorded.ContainsKey('argumentSuffix')){[string]$Recorded.argumentSuffix}else{''}
    if($suffix -cnotin @('','migrate')){throw 'QA_PROCESS_SUFFIX_UNSUPPORTED'}
    $command='^\s*"?'+[regex]::Escape($Recorded.executable)+'"?\s+"?'+[regex]::Escape($Recorded.dll)+'"?'
    if($suffix){$command+='\s+'+[regex]::Escape($suffix)}
    $command+='\s*$'
    if($Observed.commandLine -notmatch $command){throw 'QA_PROCESS_COMMAND_MISMATCH'}
}
function Get-ReplayQaListener {
    $listeners=@(Get-NetTCPConnection -State Listen -LocalPort 7855 -ErrorAction SilentlyContinue)
    if(! $listeners.Count){return 0}
    if(@($listeners | Where-Object {$_.LocalAddress -notin @('127.0.0.1','::1')}).Count){throw 'QA_PUBLIC_LISTENER_REFUSED'}
    $owners=@($listeners.OwningProcess | Select-Object -Unique)
    if($owners.Count -ne 1){throw 'QA_LISTENER_OWNERSHIP_AMBIGUOUS'}
    return [int]$owners[0]
}
function Get-ReplayQaObserved([int]$ProcessId) {
    $process=Get-Process -Id $ProcessId -ErrorAction SilentlyContinue
    if(!$process){return $null}
    $command=Get-CimInstance Win32_Process -Filter "ProcessId=$ProcessId"
    return @{pid=$process.Id;startUtcTicks=[string]$process.StartTime.ToUniversalTime().Ticks;executable=$process.Path;commandLine=$command.CommandLine}
}
function Stop-ReplayQaHost([string]$Directory) {
    $record=Read-ReplayQaJson (Join-Path $Directory 'private/Host.json') 16384
    $observed=Get-ReplayQaObserved $record.pid;$listener=Get-ReplayQaListener
    if(!$observed){if($listener){throw 'QA_UNKNOWN_PROCESS_OWNS_PORT'};return}
    Assert-ReplayQaOwner $record $observed $listener
    Stop-Process -Id $record.pid -ErrorAction Stop
    $limit=[DateTime]::UtcNow.AddSeconds(15)
    while(Get-Process -Id $record.pid -ErrorAction SilentlyContinue){if([DateTime]::UtcNow -ge $limit){throw 'QA_PROCESS_DID_NOT_STOP'};Start-Sleep -Milliseconds 150}
    if(Get-ReplayQaListener){throw 'QA_PORT_RECLAIMED_BY_UNKNOWN_PROCESS'}
}
function Read-ReplayQaAdmin([string]$File) {
    $values=@{}
    foreach($line in [IO.File]::ReadAllLines((Assert-ReplayQaPath $File))){
        if($line -match '^\s*(user|password)\s*=(.*)$'){$values[$Matches[1]]=$Matches[2].Trim()}
    }
    if(!$values.ContainsKey('user') -or !$values.ContainsKey('password')){throw 'QA_ADMIN_CNF_UNSUPPORTED_FORMAT'}
    return $values
}
function Invoke-ReplayQaReleaseVerify([string]$Release,[string]$Key) {
    $checker=Join-Path $script:ReplayQaRoot 'Tools/Content/Release.ps1'
    & $checker -Action Verify -Key $Key -Release $Release -ProtocolVersion 1 -SchemaVersion 3 | Out-Null
    if(!$?){throw 'QA_RELEASE_VERIFICATION_FAILED'}
}
function Start-ReplayQaHost([string]$Directory,[string]$DotNetPath,[string]$Dll,$Settings,[string]$Stage,[string]$DatabaseName) {
    Assert-ReplayQaTarget $DatabaseName
    if(Get-ReplayQaListener){throw 'QA_PORT_ALREADY_OWNED'}
    $config=Join-Path $Directory "private/$($Stage)Config.json"
    Write-ReplayQaJson $config $Settings
    # The retained JSON is exactly the environment object passed to the child, without another source.
    $settingsFromFile=Read-ReplayQaJson $config
    $log=Join-Path $Directory "private/Host$Stage"
    $process=Start-Process -FilePath $DotNetPath -ArgumentList ('"'+$Dll+'"') -WorkingDirectory (Split-Path $Dll) `
        -Environment $settingsFromFile -WindowStyle Hidden -PassThru -RedirectStandardOutput "$log.out" -RedirectStandardError "$log.err"
    $record=@{pid=$process.Id;startUtcTicks=[string]$process.StartTime.ToUniversalTime().Ticks;executable=$DotNetPath;dll=$Dll;
        configSha256=(Get-ReplayQaHash $config);stage=$Stage}
    Write-ReplayQaJson (Join-Path $Directory 'private/Host.json') $record
    try{
        $deadline=[DateTime]::UtcNow.AddSeconds(30)
        do{
            if($process.HasExited){throw 'QA_HOST_EXITED_BEFORE_READY'}
            $listener=Get-ReplayQaListener
            if($listener){Assert-ReplayQaOwner $record (Get-ReplayQaObserved $record.pid) $listener}
            if($listener -eq $process.Id){
                try{$version=Invoke-RestMethod 'http://127.0.0.1:7855/api/entry/version' -NoProxy -TimeoutSec 2
                    if($version.realmId -ceq 'undying-memory' -and $version.minimumAppVersion -ceq '0.2.0'){break}
                }catch{}
            }
            if([DateTime]::UtcNow -ge $deadline){throw 'QA_HOST_READINESS_TIMEOUT'}
            Start-Sleep -Milliseconds 250
        }while($true)
        $receipt=@{kind='ReplayIsolation';gameUrl='http://127.0.0.1:7855';processId=$process.Id;databaseName=$DatabaseName;
            isolatedDatabase=$true;startupConfigFile=$config;startupConfigSha256=(Get-ReplayQaHash $config)}
        Write-ReplayQaJson (Join-Path $Directory "$($Stage)Isolation.json") $receipt
        return $record
    }catch{
        # Only this just-created and revalidated process may be cleaned up. No port-based killing.
        Stop-ReplayQaHost $Directory
        throw
    }
}
function Invoke-ReplayQa {
    $directory=Assert-ReplayQaPath $Output
    Assert-ReplayQaOutput $directory -RequireNew:($Mode -eq 'Initialize')
    $dotnetPath=Assert-ReplayQaPath $(if($DotNet){$DotNet}else{Join-Path $script:ReplayQaRoot '.tools/dotnet/dotnet.exe'})
    if(!(Test-Path -LiteralPath $dotnetPath -PathType Leaf)){throw 'QA_DOTNET_MISSING'}
    $statePath=Join-Path $directory 'State.json'
    $state=if($Mode -eq 'Initialize'){@{}}else{Read-ReplayQaJson $statePath}
    if($Mode -ne 'Initialize' -and $state.schemaVersion -ne 1){throw 'QA_STATE_INVALID'}
    $publishPath=Assert-ReplayQaPath $(if($Publish){$Publish}else{$state.publish})
    $dll=Join-Path $publishPath 'AstralOath.Server.dll'
    if(!(Test-Path -LiteralPath $dll -PathType Leaf)){throw 'QA_PUBLISH_MISSING'}
    $publishHash=Get-ReplayQaHash $dll
    $publishFiles=@(Get-ReplayQaPublishSeal $publishPath)
    if($Mode -ne 'Initialize'){
        Assert-ReplayQaTarget $state.databaseName
        if($state.publish -cne $publishPath -or $state.publishSha256 -cne $publishHash){throw 'QA_PUBLISH_CHANGED'}
        Assert-ReplayQaPublish $publishPath $state.publishFiles
    }
    if($Mode -eq 'Stop'){Stop-ReplayQaHost $directory;$state.phase='Stopped';Write-ReplayQaJson $statePath $state;return}
    $keyPath=Assert-ReplayQaPath $VerificationKey
    $pair=Get-ReplayQaVerifiedPair $SeedRelease $FinalRelease $keyPath
    if($Mode -eq 'Initialize'){
        if(Get-ReplayQaListener){throw 'QA_PORT_ALREADY_OWNED'}
        $database='replay_qa_'+[guid]::NewGuid().ToString('N');Assert-ReplayQaTarget $database
        $runtimeFile=Assert-ReplayQaPath $(if($RuntimeConnectionFile){$RuntimeConnectionFile}else{Join-Path $script:ReplayQaRoot '.artifacts/identity-social-followup/server/test-connection.txt'})
        $adminPath=Assert-ReplayQaPath $(if($AdminFile){$AdminFile}else{Join-Path $script:ReplayQaRoot '.artifacts/mysql/admin.cnf'})
        $mysqlPath=Assert-ReplayQaPath $(if($MySql){$MySql}else{Join-Path $script:ReplayQaRoot '.tools/mysql/mysql-8.4.13-winx64/bin/mysql.exe'})
        if(!(Test-Path -LiteralPath $mysqlPath -PathType Leaf)){throw 'QA_MYSQL_CLIENT_MISSING'}
        $settings=New-ReplayQaSettings ([IO.File]::ReadAllText($runtimeFile).Trim()) (Read-ReplayQaAdmin $adminPath) $database $pair.seedArchive $dotnetPath
        [void][IO.Directory]::CreateDirectory($directory);New-ReplayQaPrivate (Join-Path $directory 'private')
        $state=@{schemaVersion=1;databaseName=$database;gameUrl='http://127.0.0.1:7855';publish=$publishPath;publishSha256=$publishHash;publishFiles=$publishFiles;
            seedArchive=$pair.seedArchive;finalArchive=$pair.finalArchive;baselineId=$pair.baselineId;seedRelease=$pair.seedRelease;finalRelease=$pair.finalRelease;
            seedManifestSha256=$pair.seedManifestSha256;finalManifestSha256=$pair.finalManifestSha256;
            seedIdentitySha256=$pair.seedIdentitySha256;finalIdentitySha256=$pair.finalIdentitySha256;phase='Prepared';createdUtc=[DateTime]::UtcNow.ToString('O')}
        Write-ReplayQaJson $statePath $state
        Write-ReplayQaJson (Join-Path $directory 'private/SeedConfig.json') $settings
        Assert-ReplayQaPublish $publishPath $publishFiles
        $ddl=New-ReplayQaCreateSql $database
        & $mysqlPath "--defaults-file=$adminPath" --no-login-paths --host=127.0.0.1 --port=3307 --protocol=tcp --database=information_schema --batch --raw --skip-column-names "--execute=$ddl" `
            1> (Join-Path $directory 'private/Create.out') 2> (Join-Path $directory 'private/Create.err')
        if($LASTEXITCODE -ne 0){throw 'QA_DATABASE_CREATE_FAILED'}
        $state.phase='Created';Write-ReplayQaJson $statePath $state
        Assert-ReplayQaPublish $publishPath $publishFiles
        $migration=Start-Process -FilePath $dotnetPath -ArgumentList @(('"'+$dll+'"'),'migrate') -WorkingDirectory $publishPath -Environment $settings `
            -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $directory 'private/Migrate.out') -RedirectStandardError (Join-Path $directory 'private/Migrate.err')
        $migrationOwner=@{pid=$migration.Id;startUtcTicks=[string]$migration.StartTime.ToUniversalTime().Ticks;
            executable=$dotnetPath;dll=$dll;argumentSuffix='migrate'}
        Write-ReplayQaJson (Join-Path $directory 'private/MigrateProcess.json') $migrationOwner
        try{
            $deadline=[DateTime]::UtcNow.AddMinutes(2)
            while(!$migration.HasExited){if([DateTime]::UtcNow -ge $deadline){throw 'QA_MIGRATION_TIMEOUT'};Start-Sleep -Milliseconds 250}
            if($migration.ExitCode -ne 0){throw 'QA_MIGRATION_FAILED'}
        }catch{
            $observed=Get-ReplayQaObserved $migrationOwner.pid
            if($observed){Assert-ReplayQaOwner $migrationOwner $observed 0;Stop-Process -Id $migrationOwner.pid -ErrorAction Stop}
            throw
        }
        $state.phase='Migrated';Write-ReplayQaJson $statePath $state
        Assert-ReplayQaPublish $publishPath $publishFiles
        $null=Start-ReplayQaHost $directory $dotnetPath $dll $settings 'Seed' $database
        $state.phase='Seed';Write-ReplayQaJson $statePath $state
    }else{
        foreach($name in @('seedArchive','finalArchive','baselineId','seedRelease','finalRelease','seedManifestSha256','finalManifestSha256','seedIdentitySha256','finalIdentitySha256')){
            if($state[$name] -cne $pair[$name]){throw 'QA_FROZEN_RELEASE_CHANGED'}
        }
        if($state.phase -cne 'Seed'){throw 'QA_EXPECTED_RUNNING_SEED_STATE'}
        $seedConfig=Join-Path $directory 'private/SeedConfig.json'
        $seedHost=Read-ReplayQaJson (Join-Path $directory 'private/Host.json')
        if($seedHost.stage -cne 'Seed' -or $seedHost.configSha256 -cne (Get-ReplayQaHash $seedConfig)){throw 'QA_PRIVATE_CONFIG_CHANGED'}
        $settings=Read-ReplayQaJson $seedConfig
        $connection=[Data.Common.DbConnectionStringBuilder]::new();$connection.set_ConnectionString($settings['ConnectionStrings__MySql'])
        if($connection.get_Item('database') -cne $state.databaseName -or $connection.get_Item('server') -cne '127.0.0.1' -or [string]$connection.get_Item('port') -cne '3307'){
            throw 'QA_PRIVATE_CONNECTION_TARGET_CHANGED'
        }
        Assert-ReplayQaTarget $state.databaseName ([int]$settings.Server__Port) $settings.Server__BindAddress
        if($settings.BattleReplay__PresentationArchiveId -cne $state.seedArchive){throw 'QA_PRIVATE_ARCHIVE_CHANGED'}
        Assert-ReplayQaPublish $publishPath $state.publishFiles
        Stop-ReplayQaHost $directory
        $settings.BattleReplay__PresentationArchiveId=$pair.finalArchive
        $null=Start-ReplayQaHost $directory $dotnetPath $dll $settings 'Final' $state.databaseName
        $state.phase='Final';Write-ReplayQaJson $statePath $state
    }
    Write-Output (@{status='ready';phase=$state.phase;gameUrl=$state.gameUrl;state=$statePath} | ConvertTo-Json -Compress)
}

# Dot-source is a library boundary used by the pure fixture suite, with no native/process/DB work.
if($MyInvocation.InvocationName -ne '.') {Invoke-ReplayQa}
