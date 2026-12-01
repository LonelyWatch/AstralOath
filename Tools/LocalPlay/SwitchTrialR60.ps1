#requires -Version 7.4
# R60 unchanged-schema local cutover; recovery and failure fixtures are documented in R60Trial.md.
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
    if($state.formatVersion -ne 2 -or $state.version -ne 60 -or $state.sourceVersion -ne 59){throw 'Unsupported or missing private R60 cutover state.'}
    $newPin=$state.target
    if($newPin.version -ne 60 -or $newPin.appVersion -cne '0.1.29' -or $newPin.baselineId -cnotmatch '^[0-9a-f]{32}$' -or
       $newPin.buildId -cnotmatch '^[0-9a-f]{32}$' -or $newPin.realmId -cne 'undying-memory' -or
       $newPin.gameUrl -cne 'http://127.0.0.1:7852' -or $newPin.feedUrl -cne 'http://127.0.0.1:5392'){throw 'Private target metadata is invalid.'}
    foreach($name in @('backendSha256','sharedSha256','battleSha256','manifestSha256','signatureSha256')){if($newPin.$name -cnotmatch '^[0-9a-f]{64}$'){throw 'Private target hashes are invalid.'}}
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
function Assert-R60Journal([string[]]$Rows) {
    $scripts=@(Get-NameChildItem -LiteralPath (Resolve-NamePath -Path (Join-Path $repo 'Server/Host/Foundation/Migrations')) -Filter '*.sql' -File | Sort-Object Name)
    # The reused R59 backup/rehearsal helper supports this precise source schema.
    # Any future schema addition is a separate migration design, not an unchecked R60 branch.
    if($Rows.Count -ne 37 -or $scripts.Count -ne 37){throw 'R60 draft requires the unchanged, verified R59 037 schema.'}
    for($i=0;$i -lt $scripts.Count;$i++) {
        $text=[IO.File]::ReadAllText($scripts[$i].FullName).Replace("`r`n","`n")
        $hash=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($text)))
        if($Rows[$i] -cne "$($scripts[$i].Name)`t$hash"){throw 'Migration source or live checksum changed.'}
    }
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
    if($Mode -eq 'Preflight') {
        Write-Output "R60 file/signature/baseline and source process preflight passed. No service/DB/entry/cache change performed. baseline=$($newPin.baselineId), build=$($newPin.buildId)."
        return
    }
    New-R60PrivateDirectory
    # Reuse audited local data helpers; immediately override their legacy default output/target.
    Assert-R60NoReparse (Join-Path $repo '.artifacts/arena-entry-fix/private/upgrade')
    . (Resolve-NamePath -Path (Join-Path $repo 'Tools/LocalPlay/R53Upgrade.Data.ps1'))
    $upgradeEvidence=Join-Path $repo '.artifacts/arena-r60';$upgradePrivate=$recovery
    $upgradeDll=Join-Path $newRoot 'backend/AstralOath.Server.dll'
    $journalQuery='SELECT version,HEX(checksum) FROM foundation_migrations ORDER BY version'
    if($Mode -eq 'Rollback') {
        $fenced=$true;$targetStarting=$true
        $targetHost=@($rollbackRecords|Where-Object port -EQ 7852)[0]
        $targetFeed=@($rollbackRecords|Where-Object port -EQ 5392)[0]
        Stop-R60OwnedProcess $targetHost
        $before=Get-R53Progress $upgradeDb -IncludeAttendance
        $journal=@(Invoke-R53Sql $upgradeDb $journalQuery);Assert-R60Journal $journal
        Stop-R60OwnedProcess $targetFeed
        Set-UpgradeEntry $saved $entry;$entryChanged=$true
        & (Join-Path $oldRoot 'local/Start-R59IsolatedTrial.ps1') -Repository $repo -TrialRoot $oldRoot -ServicesOnly
        Assert-R59Online
        Assert-R60Journal @(Invoke-R53Sql $upgradeDb $journalQuery)
        Test-R53Progress $before (Get-R53Progress $upgradeDb -IncludeAttendance)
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
    Stop-UpgradeProcess 7852 $oldRoot;$fenced=$true
    $journal=@(Invoke-R53Sql $upgradeDb $journalQuery);Assert-R60Journal $journal
    $before=Get-R53Progress $upgradeDb -IncludeAttendance
    # Label denotes the fenced SOURCE R59, satisfying the established restore helper allowlist.
    $backup=Backup-R53Existing 'r59-fenced' 37
    $restored=Restore-R53Rehearsal $backup
    Test-R53Progress $before (Get-R53Progress $restored -IncludeAttendance)
    Invoke-R53Migration $restored
    Assert-R60Journal @(Invoke-R53Sql $restored $journalQuery)
    Test-R53Progress $before (Get-R53Progress $restored -IncludeAttendance)
    Assert-R60Journal @(Invoke-R53Sql $upgradeDb $journalQuery)
    Test-R53Progress $before (Get-R53Progress $upgradeDb -IncludeAttendance)
    Stop-UpgradeProcess 5392 $oldRoot
    $targetStarting=$true
    $online=Start-R60Services $newRoot $newPin $repo
    Assert-R60Journal @(Invoke-R53Sql $upgradeDb $journalQuery)
    Test-R53Progress $before (Get-R53Progress $upgradeDb -IncludeAttendance)
    Set-UpgradeEntry $redirect $entry;$entryChanged=$true
    if((Get-R60Hash $entry) -cne (Get-R60Hash $redirect)){throw 'External entry publication differs.'}
    $null=Test-R60Online $newRoot $newPin $repo
    $records=@(Get-R60ServiceRecords $newRoot $newPin $repo)
    $targetMeta=$newPin|Select-Object version,appVersion,baselineId,buildId,realmId,gameUrl,feedUrl,backendSha256,sharedSha256,battleSha256,manifestSha256,signatureSha256
    $state=[ordered]@{formatVersion=2;status='active';utc=[DateTime]::UtcNow.ToString('o');version=60;appVersion=$newPin.appVersion;baselineId=$newPin.baselineId;buildId=$newPin.buildId;
        target=$targetMeta;processes=$records;
        sourceVersion=59;sourceEntryHash=$ExpectedEntryHash.ToLowerInvariant();newEntryHash=Get-R60Hash $redirect;
        hostPid=$online.hostPid;feedPid=$online.feedPid;backendSha256=$newPin.backendSha256;sharedSha256=$newPin.sharedSha256;battleSha256=$newPin.battleSha256;
        encryptedBackup=$backup.onlineBackup;backupDigest=$backup.plaintextSha256;restoreSchema=$restored;progress=$before;schemaUnchanged=$true;
        mainMigrateInvoked=$false;oldCacheTouched=$false}
    Write-R60Json $stateFile $state
    $fenced=$false
    Write-Output 'R60 active at 7852/5392 and the existing R52 entry; main progress/journal unchanged; old mother/cache immutable.'
} catch {
    $errors=[Collections.Generic.List[Exception]]::new();$errors.Add($_.Exception)
    if($fenced -and $Mode -eq 'Activate') {
        if($targetStarting){foreach($port in @(7852,5392)){try{Stop-UpgradeProcess $port $newRoot}catch{$errors.Add($_.Exception)}}}
        try {if($entryChanged){Set-UpgradeEntry $saved $entry}; & (Join-Path $oldRoot 'local/Start-R59IsolatedTrial.ps1') -Repository $repo -TrialRoot $oldRoot -ServicesOnly;Assert-R59Online} catch {$errors.Add($_.Exception)}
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
