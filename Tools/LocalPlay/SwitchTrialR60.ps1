#requires -Version 7.4
# R60 rehearsed schema37-to38 local cutover; recovery and failure fixtures are documented in R60Trial.md.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet('Preflight','Activate','Rollback')][string]$Mode,
    [Parameter(Mandatory)][string]$Repository,
    [Parameter(Mandatory)][ValidatePattern('^[a-fA-F0-9]{64}$')][string]$ExpectedEntryHash
)
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'TrialCoreR60.ps1')
$repo=(Resolve-Path -LiteralPath $Repository).Path
. (Get-R60NameHelper $repo)
. (Resolve-NamePath -Path (Join-Path $repo 'Tools/ProjectEnvironment.ps1'))
Initialize-AstralProjectEnvironment -RepositoryRoot $repo | Out-Null
. (Resolve-NamePath -Path (Join-Path $repo 'Tools/LocalPlay/LocalUpgrade.Process.ps1'))
$oldRoot=Join-Path $repo '.artifacts/windows-r59'
$newRoot=Join-Path $repo '.artifacts/windows-r60'
$entry=Join-Path $repo '.artifacts/windows-r52/local/Start-R52IsolatedTrial.ps1'
$recovery=Join-Path $repo '.artifacts/arena-r60/private/upgrade'
$saved=Join-Path $recovery 'SourceEntry.ps1'
$targetSaved=Join-Path $recovery 'TargetEntry.ps1'
$stateFile=Join-Path $recovery 'CutoverState.json'
$redirect=Join-Path $newRoot 'local/EntryTrialR60.ps1'
$oldPin=Read-R60Json (Join-Path $oldRoot 'local/trial-identity.json')
foreach($path in @($entry,$recovery,$saved,$targetSaved,$stateFile)){Assert-R60NoReparse $path}
if($Mode -eq 'Rollback') {
    if(!(Get-Acl -LiteralPath $recovery).AreAccessRulesProtected){throw 'Recovery state directory is not protected.'}
    $state=Read-R60Json $stateFile
    if($state.formatVersion -ne 3 -or $state.version -ne 60 -or $state.sourceVersion -ne 59){throw 'Unsupported or missing private R60 cutover state.'}
    $newPin=$state.target
    if($state.schemaVersion -ne 38 -or $state.sourceSchemaVersion -ne 37 -or $newPin.schemaVersion -ne 38 -or $newPin.sourceSchemaVersion -ne 37 -or $newPin.version -ne 60 -or $newPin.appVersion -cne '0.2.0' -or $newPin.baselineId -cnotmatch '^[0-9a-f]{32}$' -or
       $newPin.buildId -cnotmatch '^[0-9a-f]{32}$' -or $newPin.realmId -cne 'undying-memory' -or
       $newPin.gameUrl -cne 'http://127.0.0.1:7852' -or $newPin.feedUrl -cne 'http://127.0.0.1:5392'){throw 'Private target metadata is invalid.'}
    foreach($name in @('backendSha256','sharedSha256','battleSha256','manifestSha256','signatureSha256','feedScriptSha256','feedTrustSha256')){if($newPin.$name -cnotmatch '^[0-9a-f]{64}$'){throw 'Private target hashes are invalid.'}}
} else {$newPin=Assert-R60Package $newRoot $repo}
if($oldPin.version -ne 59 -or [version]$oldPin.appVersion -ge [version]$newPin.appVersion -or $oldPin.baselineId -ceq $newPin.baselineId){throw 'R60 must be a new application mother, following R59.'}

function Assert-R59Files {
    foreach($pair in @(@('backend/AstralOath.Server.dll','backendSha256'),@('backend/AstralOath.Shared.dll','sharedSha256'),@('backend/AstralOath.Battle.dll','battleSha256'),
        @('release/manifest.json','manifestSha256'),@('release/manifest.sig','signatureSha256'),@('client/AstralOath.exe','clientSha256'),@('client/player-baseline.json','baselineSha256'))) {
        if((Get-R60Hash (Join-Path $oldRoot $pair[0])) -cne $oldPin.($pair[1]).ToLowerInvariant()){throw 'R59 immutable source package differs.'}
    }
    $manifest=Read-R60Json (Join-Path $oldRoot 'release/manifest.json')
    if($manifest.version -ne 59 -or $manifest.schemaVersion -ne 3){throw 'Source release version/schema changed.'}
    foreach($row in $manifest.files) {
        if($row.path -cnotmatch '^yooasset/Foundation/[A-Za-z0-9_.-]+$'){throw 'Unexpected R59 signed payload path.'}
        $file=Join-R60Path (Join-Path $oldRoot 'release') $row.path
        if((Get-Item -LiteralPath $file).Length -ne $row.size -or (Get-R60Hash $file) -cne $row.sha256){throw 'Source signed payload changed.'}
    }
}
function Assert-R59Online {
    if(!(Get-UpgradeProcess 7852 $oldRoot) -or !(Get-UpgradeProcess 5392 $oldRoot)){throw 'R59 source services must be recognizable and live.'}
    $version=Invoke-RestMethod 'http://127.0.0.1:7852/api/entry/version' -NoProxy -MaximumRedirection 0 -TimeoutSec 4
    if($version.realmId -cne 'undying-memory' -or $version.minimumAppVersion -cne $oldPin.appVersion){throw 'Unexpected R59 realm or admission version.'}
    foreach($pair in @(@('manifest.json',$oldPin.manifestSha256),@('manifest.sig',$oldPin.signatureSha256))) {
        $response=Invoke-WebRequest "http://127.0.0.1:5392/$($pair[0])" -NoProxy -MaximumRedirection 0 -TimeoutSec 4
        $hash=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($response.RawContentStream.ToArray())).ToLowerInvariant()
        if($hash -cne $pair[1].ToLowerInvariant()){throw 'R59 source feed changed.'}
    }
}
function Assert-R60NoClients {
    if(@(Get-Process -Name AstralOath -ErrorAction SilentlyContinue).Count){throw 'Close all game clients normally before changing admission, services or entry.'}
}
function New-R60PrivateDirectory {
    $null=Assert-R60Artifacts $repo $recovery
    [void][IO.Directory]::CreateDirectory($recovery)
    $acl=[Security.AccessControl.DirectorySecurity]::new();$acl.SetAccessRuleProtection($true,$false)
    $current=[Security.Principal.WindowsIdentity]::GetCurrent().User
    foreach($sid in @($current,[Security.Principal.SecurityIdentifier]::new('S-1-5-18'),[Security.Principal.SecurityIdentifier]::new('S-1-5-32-544'))) {
        $acl.AddAccessRule([Security.AccessControl.FileSystemAccessRule]::new($sid,'FullControl','ContainerInherit,ObjectInherit','None','Allow'))
    }
    Assert-R60NoReparse $recovery
    Set-Acl -LiteralPath $recovery -AclObject $acl
    if(!(Get-Acl -LiteralPath $recovery).AreAccessRulesProtected){throw 'Private backup directory still inherits permissions.'}
}
Assert-R59Files
$mutex=[Threading.Mutex]::new($false,'Local\AstralOath-IsolatedTrial-7852-5392');$held=$false
$fenced=$false;$targetStarting=$false;$entryChanged=$false
try {
    try{$held=$mutex.WaitOne(30000)}catch [Threading.AbandonedMutexException]{$held=$true}
    if(!$held){throw 'Another launcher owns the service/entry lock.'}
    Assert-R60NoClients
    if($Mode -ne 'Rollback') {
        if((Get-R60Hash $entry) -cne $ExpectedEntryHash.ToLowerInvariant()){throw 'Current R52 external entry changed since operator observation.'}
        Assert-R59Online
    } else {
        if($state.status -cne 'active' -or $state.baselineId -cne $newPin.baselineId -or
           $state.sourceEntryHash -cne $ExpectedEntryHash.ToLowerInvariant() -or (Get-R60Hash $saved) -cne $state.sourceEntryHash -or
            (Get-R60Hash $targetSaved) -cne $state.newEntryHash -or (Get-R60Hash $entry) -cne $state.newEntryHash){throw 'Rollback requires the exact private source/target entry backups and active target.'}
        $rollbackRecords=@(Get-R60RollbackRecords $newRoot $newPin $state.processes $repo)
    }
    Assert-R60SchemaJournal @($newPin.expectedJournal) @($newPin.expectedJournal) 38
    if($Mode -ne 'Rollback'){
        Assert-R60SchemaJournal @(Get-R60ExpectedJournal $repo) @($newPin.expectedJournal) 38
        Assert-R60SchemaJournal @(Get-R60Journal $repo 'astraloath_uid_20261128') @($newPin.expectedJournal) 37
    }
    if($Mode -eq 'Preflight') {
        Write-Output "R60 file/signature/baseline, actual old-DLL proof, source process and exact schema37 journal preflight passed. No service/DB/entry/cache change performed. baseline=$($newPin.baselineId), build=$($newPin.buildId)."
        return
    }
    New-R60PrivateDirectory
    # Reuse audited local data helpers; immediately override their legacy default output/target.
    Assert-R60NoReparse (Join-Path $repo '.artifacts/arena-entry-fix/private/upgrade')
    . (Resolve-NamePath -Path (Join-Path $repo 'Tools/LocalPlay/R53Upgrade.Data.ps1'))
    $upgradeEvidence=Join-Path $repo '.artifacts/arena-r60';$upgradePrivate=$recovery
    $upgradeDll=Join-Path $newRoot 'backend/AstralOath.Server.dll'
    if($Mode -eq 'Rollback') {
        $fenced=$true;$targetStarting=$true
        $targetHost=@($rollbackRecords|Where-Object port -EQ 7852)[0]
        $targetFeed=@($rollbackRecords|Where-Object port -EQ 5392)[0]
        Stop-R60OwnedProcess $targetHost
        $before=Get-R60Progress $repo $upgradeDb
        Assert-R60TableNames $before @($newPin.originalTables) 38
        $journal=@(Get-R60Journal $repo $upgradeDb);Assert-R60SchemaJournal $journal @($newPin.expectedJournal) 38
        Stop-R60OwnedProcess $targetFeed
        Set-UpgradeEntry $saved $entry;$entryChanged=$true
        & (Join-Path $oldRoot 'local/Start-R59IsolatedTrial.ps1') -Repository $repo -TrialRoot $oldRoot -ServicesOnly
        Assert-R59Online
        Assert-R60SchemaJournal @(Get-R60Journal $repo $upgradeDb) @($newPin.expectedJournal) 38
        Test-R60SchemaProgress $before (Get-R60Progress $repo $upgradeDb)
        $state.status='rolledBack';Write-R60Json $stateFile $state
        $fenced=$false
        Write-Output 'R59 service and original external entry restored; current player data preserved; neither baseline cache was rewritten.'
        return
    }
    if(Test-Path -LiteralPath $stateFile){throw 'A prior R60 cutover state exists; inspect it instead of overwriting recovery evidence.'}
    if(Test-Path -LiteralPath $saved){throw 'Source entry backup already exists without a completed state; inspect the previous attempt.'}
    if(Test-Path -LiteralPath $targetSaved){throw 'Target entry backup already exists without a completed state; inspect the previous attempt.'}
    [IO.File]::Copy($entry,$saved,$false)
    [IO.File]::Copy($redirect,$targetSaved,$false)
    if((Get-R60Hash $saved) -cne $ExpectedEntryHash.ToLowerInvariant()){throw 'Entry recovery copy differs.'}
    $targetMeta=$newPin|Select-Object version,appVersion,sourceSchemaVersion,schemaVersion,expectedJournal,originalTables,baselineId,buildId,realmId,gameUrl,feedUrl,backendSha256,sharedSha256,battleSha256,manifestSha256,signatureSha256,feedScriptSha256,feedTrustSha256
    $state=[ordered]@{formatVersion=3;status='preparing';phase='sourceValidated';utc=[DateTime]::UtcNow.ToString('o');version=60;
        sourceVersion=59;sourceSchemaVersion=37;schemaVersion=38;appVersion=$newPin.appVersion;baselineId=$newPin.baselineId;buildId=$newPin.buildId;
        target=$targetMeta;processes=@();sourceEntryHash=$ExpectedEntryHash.ToLowerInvariant();newEntryHash=Get-R60Hash $redirect;
        encryptedBackup=$null;backupDigest=$null;backupReceipt='BackupState.json';restoreSchema=$null;progress=$null;mainMigrateInvoked=$false;oldCacheTouched=$false}
    Write-R60Json $stateFile $state
    Stop-UpgradeProcess 7852 $oldRoot;$fenced=$true
    Assert-R60SchemaJournal @(Get-R60Journal $repo $upgradeDb) @($newPin.expectedJournal) 37
    $before=Get-R60Progress $repo $upgradeDb
    Assert-R60TableNames $before @($newPin.originalTables) 37
    $state.progress=$before;$state.phase='sourceFenced';Write-R60Json $stateFile $state
    # Full DPAPI source backup is a recovery artifact, NEVER an automatic main restore.
    $backup=Backup-R53Existing 'r59-fenced' 37
    Write-R60Json (Join-Path $recovery $state.backupReceipt) @{formatVersion=1;sourceVersion=59;sourceSchemaVersion=37;
        sourceJournal=@($newPin.expectedJournal|Select-Object -First 37);originalTables=@($newPin.originalTables);
        encryptedFile=$backup.onlineBackup;plaintextSha256=$backup.plaintextSha256;utc=[DateTime]::UtcNow.ToString('o')}
    $state.encryptedBackup=$backup.onlineBackup;$state.backupDigest=$backup.plaintextSha256;$state.phase='sourceBackedUp';Write-R60Json $stateFile $state
    $restored=Restore-R53Rehearsal $backup
    $state.restoreSchema=$restored;$state.phase='rehearsalRestored';Write-R60Json $stateFile $state
    Assert-R60SchemaJournal @(Get-R60Journal $repo $restored) @($newPin.expectedJournal) 37
    Test-R60SchemaProgress $before (Get-R60Progress $repo $restored)
    Invoke-R53Migration $restored
    Assert-R60SchemaJournal @(Get-R60Journal $repo $restored) @($newPin.expectedJournal) 38
    $rehearsed=Get-R60Progress $repo $restored
    Test-R60SchemaProgress $before $rehearsed -RequireReplayEmpty
    # The shipped proof establishes an old-DLL normal query on schema38. Also
    # execute that exact old migrator on this fresh full backup and require noop.
    $targetDll=$upgradeDll
    try{$upgradeDll=Join-Path $oldRoot 'backend/AstralOath.Server.dll';Invoke-R53Migration $restored}finally{$upgradeDll=$targetDll}
    Assert-R60SchemaJournal @(Get-R60Journal $repo $restored) @($newPin.expectedJournal) 38
    Test-R60SchemaProgress $rehearsed (Get-R60Progress $repo $restored) -RequireReplayEmpty
    $state.phase='rehearsalVerified';Write-R60Json $stateFile $state
    # Re-read the fenced main immediately before its ONLY migration invocation.
    Assert-R60SchemaJournal @(Get-R60Journal $repo $upgradeDb) @($newPin.expectedJournal) 37
    Test-R60SchemaProgress $before (Get-R60Progress $repo $upgradeDb)
    $state.mainMigrateInvoked=$true;$state.phase='mainMigrationStarted';Write-R60Json $stateFile $state
    Invoke-R53Migration $upgradeDb
    Assert-R60SchemaJournal @(Get-R60Journal $repo $upgradeDb) @($newPin.expectedJournal) 38
    Test-R60SchemaProgress $before (Get-R60Progress $repo $upgradeDb) -RequireReplayEmpty
    $state.phase='mainMigrationVerified';Write-R60Json $stateFile $state
    Stop-UpgradeProcess 5392 $oldRoot
    $targetStarting=$true
    $online=Start-R60Services $newRoot $newPin $repo
    Assert-R60SchemaJournal @(Get-R60Journal $repo $upgradeDb) @($newPin.expectedJournal) 38
    Test-R60SchemaProgress $before (Get-R60Progress $repo $upgradeDb) -RequireReplayEmpty
    Set-UpgradeEntry $redirect $entry;$entryChanged=$true
    if((Get-R60Hash $entry) -cne (Get-R60Hash $redirect)){throw 'External entry publication differs.'}
    $null=Test-R60Online $newRoot $newPin $repo
    $state.processes=@(Get-R60ServiceRecords $newRoot $newPin $repo)
    $state.status='active';$state.phase='targetPublished';Write-R60Json $stateFile $state
    $fenced=$false
    Write-Output 'R60 active at 7852/5392 and the existing R52 entry; schema38 verified, all original73 tables unchanged, new replay tables empty at cutover; old mother/cache immutable.'

} catch {
    $errors=[Collections.Generic.List[Exception]]::new();$errors.Add($_.Exception)
    if($fenced -and $Mode -eq 'Activate') {
        if($targetStarting){foreach($port in @(7852,5392)){try{Stop-R60Process $port $newRoot $newPin $repo}catch{$errors.Add($_.Exception)}}}
        $sourceRestored=$false
        try {if($entryChanged){Set-UpgradeEntry $saved $entry}; & (Join-Path $oldRoot 'local/Start-R59IsolatedTrial.ps1') -Repository $repo -TrialRoot $oldRoot -ServicesOnly;Assert-R59Online;$sourceRestored=$true} catch {$errors.Add($_.Exception)}
        try{if($state){$state.status=if($sourceRestored){'failedSourceRestored'}else{'failedRecovery'};Write-R60Json $stateFile $state}}catch{$errors.Add($_.Exception)}
    }
    if($fenced -and $Mode -eq 'Rollback') {
        # Source startup may have bound only one port before failing. Preserve
        # strict ownership while attempting each independent recovery action.
        foreach($port in @(7852,5392)){try{Stop-UpgradeProcess $port $oldRoot}catch{$errors.Add($_.Exception)}}
        try{Set-UpgradeEntry $targetSaved $entry}catch{$errors.Add($_.Exception)}
        $targetRestored=$false
        try{$null=Assert-R60Package $newRoot $repo;$null=Start-R60Services $newRoot $newPin $repo;$null=Test-R60Online $newRoot $newPin $repo;$targetRestored=$true}catch{$errors.Add($_.Exception)}
        if($targetRestored){try{$state.status='active';Write-R60Json $stateFile $state}catch{$errors.Add($_.Exception)}}
    }
    throw [AggregateException]::new('R60 cutover failed; all transition/recovery errors are retained.',$errors)
} finally {if($held){$mutex.ReleaseMutex()};$mutex.Dispose()}
