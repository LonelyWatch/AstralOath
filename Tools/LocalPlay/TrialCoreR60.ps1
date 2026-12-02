#requires -Version 7.4
# Shared R60 functions. Dot sourcing only declares functions; no service/DB action occurs here.
Set-StrictMode -Version Latest

function Get-R60Hash([string]$Path) {
    Assert-R60NoReparse $Path
    (Get-FileHash -LiteralPath $Path -Algorithm SHA256 -ErrorAction Stop).Hash.ToLowerInvariant()
}
function Read-R60Json([string]$Path) {
    Assert-R60NoReparse $Path
    Get-Content -LiteralPath $Path -Raw -ErrorAction Stop | ConvertFrom-Json -Depth 100
}
function Write-R60Json([string]$Path,$Value) {
    Assert-R60NoReparse $Path
    $temporary=$Path+'.'+[guid]::NewGuid().ToString('N')+'.new'
    Assert-R60NoReparse $temporary
    [IO.File]::WriteAllText($temporary,($Value | ConvertTo-Json -Depth 100),[Text.UTF8Encoding]::new($false))
    [IO.File]::Move($temporary,$Path,$true)
}
function Assert-R60NoReparse([string]$Path) {
    $cursor=[IO.Path]::GetFullPath($Path)
    while($cursor) {
        $lookupErrors=@()
        $item=Get-Item -LiteralPath $cursor -Force -ErrorAction SilentlyContinue -ErrorVariable lookupErrors
        foreach($failure in $lookupErrors){if($failure.CategoryInfo.Category -ne [Management.Automation.ErrorCategory]::ObjectNotFound){throw $failure}}
        if($item -and ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw "Reparse point/junction ancestor refused: $cursor"}
        $parent=[IO.Path]::GetDirectoryName($cursor)
        if($parent -ceq $cursor){break};$cursor=$parent
    }
}
function Join-R60Path([string]$Root,[string]$Relative) {
    if ($Relative -cnotmatch '^[A-Za-z0-9_.\u4e00-\u9fff][A-Za-z0-9_\u4e00-\u9fff. /-]*\z') {
        throw "Invalid package-relative path: $Relative"
    }
    foreach ($segment in $Relative.Split('/')) {
        if (!$segment -or $segment.Trim(' ') -cne $segment -or $segment.EndsWith('.') -or
            $segment -imatch '^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9]) *(?:\.|$)') {
            throw "Invalid package-relative path: $Relative"
        }
    }
    $base=[IO.Path]::GetFullPath($Root).TrimEnd('\','/')+[IO.Path]::DirectorySeparatorChar
    $path=[IO.Path]::GetFullPath((Join-Path $Root $Relative))
    if (!$path.StartsWith($base,[StringComparison]::OrdinalIgnoreCase)) { throw 'Path escapes package.' }
    $path
}
function Assert-R60Artifacts([string]$Repository,[string]$Path) {
    $allowed=[IO.Path]::GetFullPath((Join-Path $Repository '.artifacts')).TrimEnd('\')+'\'
    $full=[IO.Path]::GetFullPath($Path)
    if (!$full.StartsWith($allowed,[StringComparison]::OrdinalIgnoreCase)) { throw 'Target must be inside the explicit repository .artifacts directory.' }
    Assert-R60NoReparse $full
    $full
}
function Get-R60Tree([string]$Root,[string[]]$Exclude=@()) {
    Assert-R60NoReparse $Root
    $base=Get-Item -LiteralPath $Root -ErrorAction Stop
    if (!$base.PSIsContainer -or ($base.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Expected an ordinary directory.' }
    $rows=[Collections.Generic.List[object]]::new()
    foreach ($item in Get-ChildItem -LiteralPath $Root -Recurse -Force -ErrorAction Stop) {
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Link refused: $($item.FullName)" }
        if ($item.PSIsContainer) { continue }
        $relative=[IO.Path]::GetRelativePath($Root,$item.FullName).Replace('\','/')
        $skip=$false
        foreach ($prefix in $Exclude) { if ($relative -ceq $prefix -or ($prefix.EndsWith('/') -and $relative.StartsWith($prefix,[StringComparison]::Ordinal))) {$skip=$true;break} }
        if (!$skip) {$rows.Add([pscustomobject]@{path=$relative;size=$item.Length;sha256=Get-R60Hash $item.FullName})}
    }
    @($rows | Sort-Object path -CaseSensitive)
}
function Copy-R60Files([string]$Source,[string]$Destination,$Rows) {
    foreach ($row in $Rows) {
        $from=Join-R60Path $Source $row.path
        $to=Join-R60Path $Destination $row.path
        Assert-R60NoReparse $from;Assert-R60NoReparse $to
        [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($to))
        [IO.File]::Copy($from,$to,$false)
        if ((Get-Item -LiteralPath $to).Length -ne $row.size -or (Get-R60Hash $to) -cne $row.sha256) { throw "Copy changed bytes: $($row.path)" }
    }
}
function Get-R60NameHelper([string]$Repository) {
    $nameHelper=Join-Path $Repository 'Tools/Naming/NonCsRewrite.ps1'
    if (!(Test-Path -LiteralPath $nameHelper -PathType Leaf)) { throw 'Project naming helper is missing.' }
    # The caller must dot-source this file at its own script scope. Exporting only
    # Resolve-NamePath would lose its private helper functions and map state.
    $nameHelper
}
function Get-R60ExpectedJournal([string]$Repository) {
    $folder=Resolve-NamePath -Path (Join-Path $Repository 'Server/Host/Foundation/Migrations')
    $scripts=@(Get-NameChildItem -LiteralPath $folder -Filter '*.sql' -File | Sort-Object Name)
    if($scripts.Count -lt 38 -or $scripts[37].Name -cne '038BattleReplay.sql'){throw 'Expected the original 37 migrations followed by 038BattleReplay.sql.'}
    @(foreach($script in $scripts[0..37]) {
        $text=[IO.File]::ReadAllText($script.FullName).Replace("`r`n","`n")
        $hash=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($text)))
        "$($script.Name)`t$hash"
    })
}
function Get-R60OriginalTables([string]$Repository) {
    $folder=Resolve-NamePath -Path (Join-Path $Repository 'Server/Host/Foundation/Migrations')
    $scripts=@(Get-NameChildItem -LiteralPath $folder -Filter '*.sql' -File | Sort-Object Name | Select-Object -First 37)
    if($scripts.Count -ne 37){throw 'Original schema37 SQL sources are incomplete.'}
    $names=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach($script in $scripts){foreach($match in [regex]::Matches([IO.File]::ReadAllText($script.FullName),'(?im)^\s*CREATE\s+TABLE\s+(?:IF\s+NOT\s+EXISTS\s+)?`?([a-z0-9_]+)`?\s*\(')){$null=$names.Add($match.Groups[1].Value)}}
    if($names.Count -ne 73 -or !$names.Contains('arena_tower_battle') -or !$names.Contains('merurin_attendance_claim')){throw 'Source SQL does not describe precisely the original73 business tables.'}
    @($names | Sort-Object -CaseSensitive)
}
function Assert-R60SchemaJournal([string[]]$Rows,[string[]]$Expected,[int]$Schema) {
    if($Schema -notin @(37,38) -or $Expected.Count -ne 38 -or $Rows.Count -ne $Schema -or
       $Expected[37] -cnotmatch '^038BattleReplay\.sql\t[A-F0-9]{64}$'){throw 'Unexpected source/target migration journal shape.'}
    $seen=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    for($i=0;$i -lt 38;$i++) {
        if($Expected[$i] -cnotmatch '^([0-9]{3}[^\t/\\]+\.sql)\t[A-F0-9]{64}$' -or !$seen.Add($Matches[1]) -or
           !($Matches[1].StartsWith(($i+1).ToString('D3'),[StringComparison]::Ordinal))){throw 'Invalid frozen migration identity/checksum.'}
        if($i -lt $Schema -and $Rows[$i] -cne $Expected[$i]){throw 'Migration source or database journal checksum changed.'}
    }
}
function Invoke-R60SchemaSql([string]$Repository,[string]$Db,[string]$Sql) {
    if($Db -cne 'astraloath_uid_20261128' -and $Db -cnotmatch '^astraloath_r53_rehearsal_[a-f0-9]{12}$'){throw 'Schema query database is not the explicit main or owned rehearsal.'}
    $mysql=Join-Path $Repository '.tools/mysql/mysql-8.4.13-winx64/bin/mysql.exe'
    $config=Join-Path $Repository '.artifacts/mysql/admin.cnf'
    Assert-R60NoReparse $mysql;Assert-R60NoReparse $config
    # Credentials stay in the existing protected option file, never argv/output.
    $rows=@($Sql | & $mysql "--defaults-file=$config" --no-login-paths --host=127.0.0.1 --port=3307 --protocol=TCP --default-character-set=utf8mb4 "--init-command=SET SESSION time_zone='+00:00'" --batch --raw --skip-column-names "--database=$Db")
    if($LASTEXITCODE -ne 0){throw 'R60 schema query failed; inspect the native error without exposing connection credentials.'}
    $rows
}
function Get-R60Journal([string]$Repository,[string]$Db) {
    @(Invoke-R60SchemaSql $Repository $Db 'SELECT version,HEX(checksum) FROM foundation_migrations ORDER BY version')
}
function Get-R60Progress([string]$Repository,[string]$Db) {
    $columns=@(Invoke-R60SchemaSql $Repository $Db "SELECT table_name,column_name FROM information_schema.columns WHERE table_schema=DATABASE() AND table_name<>'foundation_migrations' ORDER BY table_name,ordinal_position")
    $tables=[ordered]@{}
    foreach($row in $columns) {
        $parts=$row.Split("`t")
        if($parts.Count -ne 2 -or $parts[0] -cnotmatch '^[a-z0-9_]+$' -or $parts[1] -cnotmatch '^[a-z0-9_]+$'){throw 'Unexpected SQL table/column identity.'}
        if(!$tables.Contains($parts[0])){$tables[$parts[0]]=[Collections.Generic.List[string]]::new()}
        $tables[$parts[0]].Add($parts[1])
    }
    if($tables.Count -notin @(73,75)){throw 'Expected all 73 original business tables, optionally the two replay tables.'}
    $result=[ordered]@{}
    foreach($table in $tables.Keys) {
        # Include EVERY column, including arena_tower_battle.quick and attendance.
        # Sort only the fixed-size hashes locally: MySQL sort of replay JSON can exhaust sort memory.
        $expressions=@($tables[$table] | ForEach-Object {'HEX(CAST(`'+$_+'` AS BINARY))'})
        $sql='SELECT SHA2(CAST(JSON_ARRAY('+($expressions -join ',')+') AS CHAR),256) FROM `'+$table+'` LIMIT 1000001'
        $hashes=[string[]]@(Invoke-R60SchemaSql $Repository $Db $sql)
        if($hashes.Count -gt 1000000){throw 'Snapshot exceeds the explicit one-million-row per-table safety bound.'}
        foreach($hash in $hashes){if($hash -cnotmatch '^[a-f0-9]{64}$'){throw 'Invalid/truncated SQL row digest.'}}
        [Array]::Sort($hashes,[StringComparer]::Ordinal)
        $aggregate=[Security.Cryptography.IncrementalHash]::CreateHash([Security.Cryptography.HashAlgorithmName]::SHA256)
        try {foreach($hash in $hashes){$aggregate.AppendData([Text.Encoding]::UTF8.GetBytes($hash+"`n"))};$digest=[Convert]::ToHexString($aggregate.GetHashAndReset()).ToLowerInvariant()} finally {$aggregate.Dispose()}
        $result[$table]=[ordered]@{rows=$hashes.Count;sha256=$digest}
    }
    $result
}
function ConvertTo-R60TableMap($Value) {
    $map=[ordered]@{}
    if($Value -is [Collections.IDictionary]){foreach($key in $Value.Keys){$map[[string]$key]=$Value[$key]}}
    else{foreach($item in $Value.PSObject.Properties){$map[$item.Name]=$item.Value}}
    $map
}
function Assert-R60TableNames($Progress,[string[]]$Original,[int]$Schema) {
    $names=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach($name in $Original){if($name -cnotmatch '^[a-z0-9_]+$' -or !$names.Add($name)){throw 'Invalid original table contract.'}}
    if($names.Count -ne 73 -or $Schema -notin @(37,38)){throw 'Incomplete original table contract.'}
    if($Schema -eq 38){if(!$names.Add('battle_record') -or !$names.Add('battle_replay_step')){throw 'Replay tables must be additions to the original schema.'}}
    $map=ConvertTo-R60TableMap $Progress
    if($map.Count -ne $names.Count){throw 'Business table count differs from the frozen source/target contract.'}
    foreach($key in $map.Keys){if(!$names.Contains($key)){throw "Business table identity differs from the frozen contract: $key"}}
}
function Test-R60SchemaProgress($Before,$After,[switch]$RequireReplayEmpty) {
    $beforeMap=ConvertTo-R60TableMap $Before;$afterMap=ConvertTo-R60TableMap $After
    if($beforeMap.Count -notin @(73,75) -or $afterMap.Count -notin @(73,75)){throw 'Incomplete original/target business table snapshot.'}
    foreach($required in @('arena_tower_battle','merurin_attendance_claim')){if(!$beforeMap.Contains($required) -or !$afterMap.Contains($required)){throw 'Original quick/attendance table is missing.'}}
    foreach($key in $beforeMap.Keys) {
        $a=$beforeMap[$key];$b=$afterMap[$key]
        if(!$b -or [long]$a.rows -lt 0 -or $a.sha256 -cnotmatch '^[a-f0-9]{64}$' -or
           [long]$a.rows -ne [long]$b.rows -or $a.sha256 -cne $b.sha256){throw "Player table data changed: $key"}
    }
    foreach($key in $afterMap.Keys){if(!$beforeMap.Contains($key) -and $key -cnotin @('battle_record','battle_replay_step')){throw "Unexpected added table: $key"}}
    foreach($key in @('battle_record','battle_replay_step')) {
        if($afterMap.Count -eq 75 -and !$afterMap.Contains($key)){throw 'Target replay table is missing.'}
        if($RequireReplayEmpty -and (!$afterMap.Contains($key) -or [long]$afterMap[$key].rows -ne 0)){throw 'Replay tables must be empty at the fenced migration boundary.'}
    }
}
function Assert-R60OldCompatibility($Proof,[string]$OldHash,[string[]]$Expected) {
    if($Proof.formatVersion -ne 1 -or $Proof.sourceVersion -ne 59 -or $Proof.targetSchemaVersion -ne 38 -or
       $Proof.oldBackendSha256 -cne $OldHash.ToLowerInvariant() -or $Proof.oldEmbeddedMigrations -ne 37 -or
       !$Proof.migrateNoop -or !$Proof.normalQueryPassed -or !$Proof.allTableDigestsUnchanged -or
       $Proof.tableCount -ne 76 -or $Proof.schema -cnotmatch '^(battle_record_[a-f0-9]{32}|astraloath_r53_rehearsal_[a-f0-9]{12})$'){throw 'Actual old R59 migration-noop and normal-query proof is missing or belongs to another backend.'}
    Assert-R60SchemaJournal @($Proof.journal) $Expected 38
    $before=ConvertTo-R60TableMap $Proof.before;$after=ConvertTo-R60TableMap $Proof.after
    if($before.Count -ne 76 -or $after.Count -ne 76 -or !$before.Contains('foundation_migrations') -or
       !$after.Contains('foundation_migrations') -or $before['foundation_migrations'].rows -ne 38 -or
       ($before['foundation_migrations'] | ConvertTo-Json -Compress) -cne ($after['foundation_migrations'] | ConvertTo-Json -Compress)){throw 'Compatibility proof omitted or changed its full migration journal table.'}
    $before.Remove('foundation_migrations');$after.Remove('foundation_migrations')
    Test-R60SchemaProgress $before $after
}
function Get-R60HostSettings($Pin) {
    if($Pin.version -ne 60 -or $Pin.schemaVersion -ne 38 -or $Pin.sourceSchemaVersion -ne 37 -or
       $Pin.appVersion -cne '0.2.0' -or $Pin.buildId -cnotmatch '^[a-f0-9]{32}$'){throw 'Invalid R60 schema/replay host contract.'}
    [ordered]@{Server__Port='7852';Server__BindAddress='127.0.0.1';Entry__MinimumAppVersion=$Pin.appVersion;
        BattleReplay__PresentationArchiveId=$Pin.buildId;ASPNETCORE_ENVIRONMENT='Development';DOTNET_ENVIRONMENT='Development';Logging__LogLevel__Default='Warning'}
}
function Get-R60HostConfigHash($Pin) {
    $json=Get-R60HostSettings $Pin | ConvertTo-Json -Compress
    [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($json))).ToLowerInvariant()
}
function Get-R60FeedArguments([string]$Trial,[string]$Repository) {
    @('-I',('"'+(Join-Path $Trial 'local/ArchiveFeed.py')+'"'),'--bind','127.0.0.1','--port','5392',
        '--current-root',('"'+(Join-Path $Trial 'release')+'"'),'--archive-root',('"'+(Join-Path $Repository '.artifacts/releases')+'"'),
        '--trust',('"'+(Join-Path $Trial 'local/FeedTrust.json')+'"'))
}
function Get-R60FeedPattern([string]$Trial,[string]$Repository) {
    $parts=@(foreach($argument in Get-R60FeedArguments $Trial $Repository){
        if($argument.StartsWith('"') -and $argument.EndsWith('"')){'"?'+[regex]::Escape($argument.Trim('"'))+'"?'}else{[regex]::Escape($argument)}
    })
    '(?:^|\s)'+($parts -join '\s+')+'\s*$'
}
function Get-R60FeedLaunchHash($Pin) {
    foreach($field in @('manifestSha256','feedScriptSha256','feedTrustSha256')){if($Pin.$field -cnotmatch '^[a-f0-9]{64}$'){throw 'Invalid feed launch identity.'}}
    $identity='ArchiveFeedV1'+"`n"+$Pin.manifestSha256+"`n"+$Pin.feedScriptSha256+"`n"+$Pin.feedTrustSha256
    [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($identity))).ToLowerInvariant()
}
function Assert-R60PresentationIdentity([string]$Release,[string]$BuildId,[string]$BaselineId) {
    $path=Join-Path $Release 'ReplayIdentity.json'
    Assert-R60NoReparse $path
    if((Get-Item -LiteralPath $path).Length -gt 4096){throw 'Signed replay identity exceeds its bound.'}
    $identity=Read-R60Json $path
    if($identity.archiveId -cne $BuildId -or $identity.baselineId -cne $BaselineId -or
       $identity.platform -cne 'StandaloneWindows64' -or $identity.architecture -cne 'x64' -or
       $identity.presentationContract -ne 1 -or $identity.presentationPackage -cne 'ReplayArchive' -or
       $identity.packageVersion -cne 'foundation-60'){throw 'Signed replay identity differs from this completed build/mother.'}
}
function Get-R60Trust([string]$Client) {
    $path=Join-Path $Client 'AstralOath_Data/resources.assets'
    Assert-R60NoReparse $path
    $bytes=[IO.File]::ReadAllBytes($path)
    $text=[Text.Encoding]::Latin1.GetString($bytes)
    $matches=[regex]::Matches($text,'\{[^{}\x00]{0,2048}"manifestUrl"[^{}\x00]{1,2048}\}')
    if ($matches.Count -ne 1) { throw 'Expected exactly one embedded signed-source configuration.' }
    $trust=$matches[0].Value | ConvertFrom-Json
    if ($trust.manifestUrl -cne 'http://127.0.0.1:5392/manifest.json' -or
        $trust.signatureUrl -cne 'http://127.0.0.1:5392/manifest.sig') { throw 'New player must embed the actual 5392 feed URLs.' }
    $trust
}
function Assert-R60Release([string]$Release,[string]$Client) {
    Assert-R60NoReparse $Release;Assert-R60NoReparse $Client
    $manifestPath=Join-Path $Release 'manifest.json'
    $signaturePath=Join-Path $Release 'manifest.sig'
    if ((Get-Item -LiteralPath $manifestPath).Length -gt 1048576) { throw 'Signed manifest is too large.' }
    $manifest=Read-R60Json $manifestPath
    if ($manifest.version -ne 60 -or $manifest.schemaVersion -ne 3 -or $manifest.protocolVersion -ne 1) { throw 'Expected content 60, schema 3, protocol 1.' }
    if (@($manifest.files).Count -lt 3 -or @($manifest.files).Count -gt 4096) { throw 'Invalid signed payload count.' }
    $trust=Get-R60Trust $Client
    $rsa=[Security.Cryptography.RSA]::Create()
    try {
        $key=[Security.Cryptography.RSAParameters]::new()
        $key.Modulus=[Convert]::FromBase64String($trust.modulus)
        $key.Exponent=[Convert]::FromBase64String($trust.exponent)
        $rsa.ImportParameters($key)
        if (!$rsa.VerifyData([IO.File]::ReadAllBytes($manifestPath),[IO.File]::ReadAllBytes($signaturePath),
            [Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pkcs1)) { throw 'Release is not signed by the new player embedded key.' }
    } finally {$rsa.Dispose()}
    $names=[Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($row in $manifest.files) {
        if (($row.path -cne 'ReplayIdentity.json' -and $row.path -cnotmatch '^yooasset/(Foundation|ReplayArchive)/[A-Za-z0-9_.-]+$') -or !$names.Add($row.path) -or
            $row.sha256 -cnotmatch '^[0-9a-f]{64}$' -or $row.size -le 0) { throw 'Invalid, duplicate or empty signed entry.' }
        $file=Join-R60Path $Release $row.path
        if ((Get-Item -LiteralPath $file).Length -ne $row.size -or (Get-R60Hash $file) -cne $row.sha256) { throw "Signed payload mismatch: $($row.path)" }
    }
    foreach ($required in @('Foundation_foundation-60.bytes','Foundation_foundation-60.hash','Foundation.version')) {
        if (!$names.Contains('yooasset/Foundation/'+$required)) { throw "Signed YooAsset member missing: $required" }
    }
    if ([IO.File]::ReadAllText((Join-Path $Release 'yooasset/Foundation/Foundation.version')).Trim() -cne 'foundation-60') { throw 'YooAsset version differs.' }
    foreach ($required in @('ReplayArchive_foundation-60.bytes','ReplayArchive_foundation-60.hash','ReplayArchive.version')) {
        if (!$names.Contains('yooasset/ReplayArchive/'+$required)) { throw "Signed replay package member missing: $required" }
    }
    if(!$names.Contains('ReplayIdentity.json') -or [IO.File]::ReadAllText((Join-Path $Release 'yooasset/ReplayArchive/ReplayArchive.version')).Trim() -cne 'foundation-60'){throw 'Independent signed replay package/identity is missing.'}
    $manifest
}
function ConvertTo-R60CodeRows($Rows,[string]$Label) {
    $map=[Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
    foreach($row in @($Rows)) {
        if(!$row -or $row.name -cnotmatch '^[A-Za-z0-9_.-]+$' -or $row.name.EndsWith('.') -or
           $row.sha256 -cnotmatch '^[0-9a-f]{64}$' -or [long]$row.size -le 0 -or $map.ContainsKey($row.name)){throw "Invalid or duplicate $Label code row."}
        $map.Add($row.name,$row)
    }
    if(!$map.Count){throw "Missing $Label code rows."}
    return ,$map
}
function Assert-R60BuildContract($MotherPackage,$Archive,$Player,$ContentPackage,$Code,[string]$BaselineId,
    [string]$MotherBuildId,[string]$BuildId,[bool]$Separate) {
    $motherVersion=if($Separate){59}else{60}
    if($BaselineId -cnotmatch '^[a-f0-9]{32}$' -or $MotherBuildId -cnotmatch '^[a-f0-9]{32}$' -or $BuildId -cnotmatch '^[a-f0-9]{32}$' -or
       ($Separate -and $MotherBuildId -ceq $BuildId) -or (!$Separate -and $MotherBuildId -cne $BuildId)){throw 'Mother/current build IDs are invalid.'}
    foreach($pair in @(@($MotherPackage,$motherVersion),@($ContentPackage,60))) {
        $receipt=$pair[0];$version=[int]$pair[1]
        if($receipt.packageName -cne 'Foundation' -or $receipt.contentVersion -ne $version -or $receipt.baselineId -cne $BaselineId -or
           $receipt.packageDirectory -cne "bundles/StandaloneWindows64/Foundation/foundation-$version" -or
           $receipt.replayPackageDirectory -cne "bundles/StandaloneWindows64/ReplayArchive/foundation-$version"){throw 'Mother/current package version, baseline or independent replay directory mismatch.'}
    }
    if($Archive.packageName -cne 'Foundation' -or $Archive.variant -cne 'Win64' -or !$Archive.development -or $Archive.contentVersion -ne $motherVersion -or
       $Player.baselineId -cne $BaselineId -or $Player.appVersion -cne '0.2.0' -or $Player.platform -cne 'StandaloneWindows64' -or
       $Player.architecture -cne 'x64' -or !$Player.requiresDownloadedContent -or $Player.contentVersion -ne 0){throw 'Actual Minimal app0.2.0 mother archive or player identity mismatch.'}
    foreach($field in @('baselineId','appVersion','platform','architecture','requiresDownloadedContent','contentVersion')) {
        if($Archive.player.$field -cne $Player.$field){throw "Mother archive/player field differs: $field"}
    }
    foreach($field in @('entryAssembly','entryType')) {
        if([string]::IsNullOrWhiteSpace($MotherPackage.$field) -or $Archive.$field -cne $MotherPackage.$field -or
           $ContentPackage.$field -cne $MotherPackage.$field -or $Code.$field -cne $MotherPackage.$field){throw 'Mother/current code entry mismatch.'}
    }
    if($Code.formatVersion -ne 1 -or $Code.baselineId -cne $BaselineId -or $Code.platform -cne $Player.platform -or $Code.architecture -cne $Player.architecture){throw 'Current code snapshot belongs to a different mother/platform.'}
    $stripped=ConvertTo-R60CodeRows $Archive.strippedAssemblies 'mother stripped'
    $initial=ConvertTo-R60CodeRows $Archive.metadataAssemblies 'mother initial metadata'
    $current=ConvertTo-R60CodeRows $Code.aotMetadata 'current AOT metadata'
    $hot=ConvertTo-R60CodeRows $Code.assemblies 'current hot'
    if(!$hot.ContainsKey($Code.entryAssembly)){throw 'Current hot code does not contain its entry assembly.'}
    foreach($row in @($initial.Values)+@($current.Values)) {
        if(!$stripped.ContainsKey($row.name) -or $row.size -ne $stripped[$row.name].size -or $row.sha256 -cne $stripped[$row.name].sha256){throw 'Current/initial AOT metadata differs from the immutable mother stripped archive.'}
    }
    foreach($name in $initial.Keys){if(!$current.ContainsKey($name)){throw 'Current AOT metadata omitted an initial mother metadata assembly.'}}
}
function Get-R60BuildInputs([string]$BuildRoot,[string]$ContentBuildRoot,[string]$BaselineId) {
    $mother=(Resolve-Path -LiteralPath $BuildRoot).Path;Assert-R60NoReparse $mother
    $content=if($ContentBuildRoot){(Resolve-Path -LiteralPath $ContentBuildRoot).Path}else{$mother};Assert-R60NoReparse $content
    $separate=![string]::Equals($mother,$content,[StringComparison]::OrdinalIgnoreCase)
    $motherVersion=if($separate){59}else{60}
    if((Split-Path -Leaf $mother) -cnotmatch "^player-v$motherVersion-([a-f0-9]{32})$"){throw 'Use the actual completed player-v59 mother plus hot-v60 content, or the explicit single player-v60 path.'}
    $motherId=$Matches[1]
    if($separate){if((Split-Path -Leaf $content) -cnotmatch '^hot-v60-([a-f0-9]{32})$'){throw 'Separate current content must be the actual completed hot-v60 directory.'};$buildId=$Matches[1]}else{$buildId=$motherId}
    $motherPackage=Read-R60Json (Join-Path $mother 'package.complete.json')
    $archive=Read-R60Json (Join-Path $mother 'baseline.complete.json')
    $player=Read-R60Json (Join-Path $mother 'player-baseline.json')
    $package=Read-R60Json (Join-Path $content 'package.complete.json')
    $snapshot=Join-Path $content 'sources/Assets/Game/HotUpdate/Generated'
    $code=Read-R60Json (Join-Path $snapshot 'manifest.json')
    Assert-R60BuildContract $motherPackage $archive $player $package $code $BaselineId $motherId $buildId $separate
    foreach($pair in @(@($mother,$motherPackage),@($content,$package))) {
        foreach($relative in @($pair[1].packageDirectory,$pair[1].replayPackageDirectory)) {
            $directory=Join-R60Path $pair[0] $relative;Assert-R60NoReparse $directory
            if(!(Test-Path -LiteralPath $directory -PathType Container)){throw 'Completed mother/current package directory is missing.'}
            $name=if($relative.Contains('/ReplayArchive/')){'ReplayArchive'}else{'Foundation'}
            if([IO.File]::ReadAllText((Join-Path $directory ($name+'.version'))).Trim() -cne (Split-Path -Leaf $relative)){throw 'Package version marker differs from its immutable receipt.'}
        }
    }
    foreach($kind in @('hot','aot')) {
        $rows=if($kind -ceq 'hot'){@($code.assemblies)}else{@($code.aotMetadata)}
        foreach($row in $rows){$file=Join-R60Path $snapshot ($kind+'/'+$row.name+'.bytes');if((Get-Item -LiteralPath $file).Length -ne $row.size -or (Get-R60Hash $file) -cne $row.sha256){throw 'Current code snapshot bytes differ from their manifest.'}}
    }
    $stripped=Join-Path $mother 'stripped-aot';Assert-R60NoReparse $stripped
    $files=@(Get-ChildItem -LiteralPath $stripped -File -Filter '*.dll')
    if($files.Count -ne @($archive.strippedAssemblies).Count){throw 'Mother stripped-AOT directory contains missing or unarchived DLLs.'}
    foreach($row in $archive.strippedAssemblies){$file=Join-R60Path $stripped ($row.name+'.dll');if((Get-Item -LiteralPath $file).Length -ne $row.size -or (Get-R60Hash $file) -cne $row.sha256){throw 'Mother stripped-AOT bytes differ from their immutable archive.'}}
    [pscustomobject]@{MotherRoot=$mother;ContentRoot=$content;MotherPackage=$motherPackage;Archive=$archive;Player=$player;ContentPackage=$package;Code=$code;Snapshot=$snapshot;
        MotherBuildId=$motherId;BuildId=$buildId;MotherContentVersion=$motherVersion;SeparateContentBuild=$separate}
}
function Write-R60BuildProofs([string]$Trial,$Inputs) {
    foreach($pair in @(@('mother/package.complete.json',(Join-Path $Inputs.MotherRoot 'package.complete.json')),
        @('mother/baseline.complete.json',(Join-Path $Inputs.MotherRoot 'baseline.complete.json')),
        @('current/package.complete.json',(Join-Path $Inputs.ContentRoot 'package.complete.json')),
        @('current/code-manifest.json',(Join-Path $Inputs.Snapshot 'manifest.json')))) {
        $target=Join-R60Path $Trial ('local/proofs/'+$pair[0]);Assert-R60NoReparse $target;Assert-R60NoReparse $pair[1]
        [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target));[IO.File]::Copy($pair[1],$target,$false)
    }
}
function Assert-R60BuildProofs([string]$Trial,$Pin) {
    if($Pin.formatVersion -ne 4 -or $Pin.motherContentVersion -notin @(59,60) -or $Pin.separateContentBuild -isnot [bool]){throw 'Unexpected format4 build proof identity.'}
    $mother=Read-R60Json (Join-Path $Trial 'local/proofs/mother/package.complete.json')
    $archive=Read-R60Json (Join-Path $Trial 'local/proofs/mother/baseline.complete.json')
    $current=Read-R60Json (Join-Path $Trial 'local/proofs/current/package.complete.json')
    $code=Read-R60Json (Join-Path $Trial 'local/proofs/current/code-manifest.json')
    $player=Read-R60Json (Join-Path $Trial 'client/player-baseline.json')
    Assert-R60BuildContract $mother $archive $player $current $code $Pin.baselineId $Pin.motherBuildId $Pin.buildId $Pin.separateContentBuild
    if($mother.contentVersion -ne $Pin.motherContentVersion){throw 'Pinned mother content version differs from its preserved receipt.'}
}
function Assert-R60Package([string]$Trial,[string]$Repository) {
    Assert-R60NoReparse $Trial
    $pin=Read-R60Json (Join-Path $Trial 'local/trial-identity.json')
    if ($pin.formatVersion -ne 4 -or $pin.version -ne 60 -or $pin.schemaVersion -ne 38 -or $pin.sourceSchemaVersion -ne 37 -or $pin.appVersion -cne '0.2.0' -or
        $pin.baselineId -cnotmatch '^[0-9a-f]{32}$' -or $pin.buildId -cnotmatch '^[0-9a-f]{32}$' -or
        $pin.realmId -cne 'undying-memory' -or $pin.gameUrl -cne 'http://127.0.0.1:7852' -or
        $pin.feedUrl -cne 'http://127.0.0.1:5392') { throw 'Unexpected R60 identity.' }
    $null=Get-R60FeedLaunchHash $pin
    $actual=@(Get-R60Tree $Trial @('local/runtime/','local/trial-identity.json'))
    if ($actual.Count -ne @($pin.files).Count) { throw 'Unexpected package files.' }
    $expected=@{}; foreach($row in $pin.files) {if($expected.ContainsKey($row.path)){throw 'Duplicate inventory entry.'};$expected[$row.path]=$row}
    foreach($row in $actual) {if(!$expected.ContainsKey($row.path) -or $row.size -ne $expected[$row.path].size -or $row.sha256 -cne $expected[$row.path].sha256){throw "Package changed: $($row.path)"}}
    foreach($dependency in $pin.dependencies) {
        $file=if($dependency.path.StartsWith('Tools/')) {Resolve-NamePath -Path (Join-Path $Repository $dependency.path)} else {Join-R60Path $Repository $dependency.path}
        if((Get-R60Hash $file) -cne $dependency.sha256){throw "Workspace prerequisite changed: $($dependency.path)"}
    }
    if((Get-R60Hash (Join-Path $Trial 'local/ArchiveFeed.py')) -cne $pin.feedScriptSha256 -or
       (Get-R60Hash (Join-Path $Trial 'local/FeedTrust.json')) -cne $pin.feedTrustSha256){throw 'Pinned archive-feed source/public key changed.'}
    $feedTrust=Read-R60Json (Join-Path $Trial 'local/FeedTrust.json')
    $embeddedTrust=Get-R60Trust (Join-Path $Trial 'client')
    if($feedTrust.modulus -cne $embeddedTrust.modulus -or $feedTrust.exponent -cne $embeddedTrust.exponent){throw 'Archive feed key differs from the actual mother embedded trust.'}
    Assert-R60SchemaJournal @($pin.expectedJournal) @($pin.expectedJournal) 38
    $oldPin=Read-R60Json (Join-Path $Repository '.artifacts/windows-r59/local/trial-identity.json')
    $compatibility=Read-R60Json (Join-Path $Trial 'local/proofs/OldCompatibility.json')
    Assert-R60OldCompatibility $compatibility $oldPin.backendSha256 @($pin.expectedJournal)
    $tables=ConvertTo-R60TableMap $compatibility.before;$tables.Remove('foundation_migrations')
    Assert-R60TableNames $tables @($pin.originalTables) 38
    $baseline=Read-R60Json (Join-Path $Trial 'client/player-baseline.json')
    if($baseline.baselineId -cne $pin.baselineId -or $baseline.appVersion -cne $pin.appVersion -or
       $baseline.platform -cne 'StandaloneWindows64' -or $baseline.architecture -cne 'x64' -or
       !$baseline.requiresDownloadedContent -or $baseline.contentVersion -ne 0){throw 'Player baseline mismatch.'}
    Assert-R60BuildProofs $Trial $pin
    foreach($pair in @(@('AstralOath.Server.dll','backendSha256'),@('AstralOath.Shared.dll','sharedSha256'),@('AstralOath.Battle.dll','battleSha256'))) {
        $file=Join-Path $Trial ('backend/'+$pair[0])
        if((Get-R60Hash $file) -cne $pin.($pair[1]) -or [Reflection.AssemblyName]::GetAssemblyName($file).Name -cne [IO.Path]::GetFileNameWithoutExtension($pair[0])) {throw 'Backend DLL identity mismatch.'}
    }
    $null=Assert-R60Release (Join-Path $Trial 'release') (Join-Path $Trial 'client')
    Assert-R60PresentationIdentity (Join-Path $Trial 'release') $pin.buildId $pin.baselineId
    $pin
}
function Test-R60Online([string]$Trial,$Pin,[string]$Repository) {
    $api=Get-R60Process 7852 $Trial $Pin $Repository; $feed=Get-R60Process 5392 $Trial $Pin $Repository
    if(!$api -or !$feed){throw 'Both pinned R60 services must be running.'}
    $config=Read-R60Json (Join-Path $Trial 'local/runtime/HostConfig.json')
    if($config.formatVersion -ne 1 -or $config.schemaVersion -ne 38 -or $config.buildId -cne $Pin.buildId -or
       $config.sha256 -cne (Get-R60HostConfigHash $Pin) -or $config.host.pid -ne $api.Id -or $config.host.launchHash -cne $Pin.backendSha256 -or
       ($config.settings | ConvertTo-Json -Compress) -cne ((Get-R60HostSettings $Pin) | ConvertTo-Json -Compress)){throw 'Live host replay/configuration receipt differs from its pinned launch.'}
    $null=Get-R60OwnedProcess $config.host
    Assert-R60SchemaJournal @(Get-R60Journal $Repository 'astraloath_uid_20261128') @($Pin.expectedJournal) 38
    $health=Invoke-RestMethod "$($Pin.gameUrl)/health/ready" -NoProxy -MaximumRedirection 0 -TimeoutSec 4
    $version=Invoke-RestMethod "$($Pin.gameUrl)/api/entry/version" -NoProxy -MaximumRedirection 0 -TimeoutSec 4
    if($health.Trim() -cne 'Healthy' -or $version.realmId -cne $Pin.realmId -or $version.minimumAppVersion -cne $Pin.appVersion){throw 'R60 host readiness/realm/minimum app mismatch.'}
    foreach($pair in @(@('manifest.json',$Pin.manifestSha256),@('manifest.sig',$Pin.signatureSha256))) {
        $response=Invoke-WebRequest "$($Pin.feedUrl)/$($pair[0])" -NoProxy -MaximumRedirection 0 -TimeoutSec 4
        $actual=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($response.RawContentStream.ToArray())).ToLowerInvariant()
        if($actual -cne $pair[1]){throw '5392 is serving different signed bytes.'}
    }
    [pscustomobject]@{hostPid=$api.Id;feedPid=$feed.Id}
}
function Wait-R60Ready([Diagnostics.Process]$Process,[int]$Port,[scriptblock]$Check) {
    $end=[DateTime]::UtcNow.AddSeconds(30); $last=$null
    while([DateTime]::UtcNow -lt $end) {
        $Process.Refresh(); if($Process.HasExited){throw "Service $Port exited; inspect its local/runtime log."}
        if((Get-UpgradeListener $Port) -eq $Process.Id) {
            try {& $Check;return} catch {$last=$_}
        }
        Start-Sleep -Milliseconds 250
    }
    if($last){throw $last};throw "Timed out waiting for pinned service $Port."
}
function New-R60ProcessRecord($Process,[int]$Port,[string]$Executable,[string]$CommandPattern,[string]$LaunchHash='') {
    [pscustomobject]@{pid=$Process.Id;port=$Port;startUtcTicks=[string]$Process.StartTime.ToUniversalTime().Ticks;
        executable=[IO.Path]::GetFullPath($Executable);commandPattern=$CommandPattern;launchHash=$LaunchHash}
}
function Get-R60OwnedProcess($Record) {
    $lookupErrors=@()
    $found=@(Get-Process -Id ([int]$Record.pid) -ErrorAction SilentlyContinue -ErrorVariable lookupErrors)
    if(!$found.Count) {
        foreach($failure in $lookupErrors){if($failure.CategoryInfo.Category -ne [Management.Automation.ErrorCategory]::ObjectNotFound){throw $failure}}
        return $null
    }
    if($found.Count -ne 1){throw 'R60 process ownership lookup is ambiguous.'}
    $process=$found[0];$process.Refresh()
    if($process.HasExited){return $null}
    if($process.Id -ne $Record.pid -or [string]$process.StartTime.ToUniversalTime().Ticks -cne $Record.startUtcTicks -or
       !([IO.Path]::GetFullPath($process.Path).Equals($Record.executable,[StringComparison]::OrdinalIgnoreCase))){throw 'R60 process identity changed or PID was reused; refusing termination.'}
    $details=Get-CimInstance Win32_Process -Filter "ProcessId=$($Record.pid)" -ErrorAction Stop
    if(!$details -or $details.CommandLine -notmatch $Record.commandPattern){throw 'R60 process command identity changed; refusing termination.'}
    $process
}
function Stop-R60OwnedProcess($Record) {
    $process=Get-R60OwnedProcess $Record
    if($null -eq $process){return}
    $process.Kill()
    if(!$process.WaitForExit(12000)){throw 'Owned R60 child did not exit within 12 seconds.'}
}
function Get-R60Process([int]$Port,[string]$Trial,$Pin,[string]$Repository) {
    if($Port -eq 7852){return Get-UpgradeProcess $Port $Trial}
    if($Port -ne 5392){throw 'Unexpected R60 service port.'}
    $listener=Get-UpgradeListener $Port
    if(!$listener){return $null}
    $record=Read-R60Json (Join-Path $Trial 'local/runtime/isolated-feed.json')
    $spec=@(Get-R60ServiceSpecs $Trial $Pin $Repository | Where-Object port -EQ 5392)[0]
    if($record.pid -ne $listener -or $record.port -ne $Port -or $record.commandPattern -cne $spec.commandPattern -or
       $record.launchHash -cne $spec.launchHash -or !([IO.Path]::GetFullPath($record.executable).Equals($spec.executable,[StringComparison]::OrdinalIgnoreCase))){throw 'Unrecognized archive-feed launch receipt.'}
    $process=Get-R60OwnedProcess $record
    if(!$process){throw 'Recorded archive-feed process exited during ownership validation.'}
    $process
}
function Stop-R60Process([int]$Port,[string]$Trial,$Pin,[string]$Repository) {
    $process=Get-R60Process $Port $Trial $Pin $Repository
    if(!$process){return}
    $process.Kill()
    if(!$process.WaitForExit(12000)){throw 'R60 service did not stop within12 seconds.'}
}
function Get-R60ServiceSpecs([string]$Trial,$Pin,[string]$Repository) {
    [pscustomobject]@{port=7852;executable=(Join-Path $Repository '.tools/dotnet/dotnet.exe');
        commandPattern=('"?'+[regex]::Escape((Join-Path $Trial 'backend/AstralOath.Server.dll'))+'"?\s*$');launchHash=$Pin.backendSha256}
    [pscustomobject]@{port=5392;executable=(Join-Path $Repository '.tools/python/cpython-3.12.12-windows-x86_64-none/python.exe');
        commandPattern=(Get-R60FeedPattern $Trial $Repository);launchHash=(Get-R60FeedLaunchHash $Pin)}
}
function Get-R60ServiceRecords([string]$Trial,$Pin,[string]$Repository) {
    foreach($spec in Get-R60ServiceSpecs $Trial $Pin $Repository) {
        $process=Get-R60Process $spec.port $Trial $Pin $Repository
        if(!$process){throw 'Cannot capture a live activation service identity.'}
        $record=New-R60ProcessRecord $process $spec.port $spec.executable $spec.commandPattern $spec.launchHash
        $null=Get-R60OwnedProcess $record
        $record
    }
}
function Assert-R60RecordedServices([string]$Trial,$Pin,$Records,[string]$Repository) {
    if(@($Records).Count -ne 2){throw 'Private cutover state must record exactly two target processes.'}
    foreach($spec in Get-R60ServiceSpecs $Trial $Pin $Repository) {
        $roleRecords=@($Records|Where-Object port -EQ $spec.port)
        if($roleRecords.Count -ne 1){throw 'Private cutover state has duplicate or missing service roles.'}
        $record=$roleRecords[0]
        if([int]$record.pid -le 0 -or $record.startUtcTicks -cnotmatch '^[0-9]{15,19}$' -or
           !([IO.Path]::GetFullPath($record.executable).Equals([IO.Path]::GetFullPath($spec.executable),[StringComparison]::OrdinalIgnoreCase)) -or
           $record.commandPattern -cne $spec.commandPattern -or $record.launchHash -cne $spec.launchHash){throw 'Private target process identity does not match its launch contract.'}
        $listener=Get-UpgradeListener $spec.port
        if($listener -and $listener -ne $record.pid){throw 'An unknown process owns a target port; rollback refused before mutation.'}
        # No disk hash is re-read: the target package may be damaged. Identity is
        # the protected activation-time PID/ticks/exe/command and launch hash.
        $null=Get-R60OwnedProcess $record
    }
}
function Get-R60RollbackRecords([string]$Trial,$Pin,$ActivationRecords,[string]$Repository) {
    $path=Join-Path $Trial 'local/runtime/ServiceState.json'
    $records=@($ActivationRecords)
    if(Test-Path -LiteralPath $path -PathType Leaf) {
        $current=Read-R60Json $path
        if($current.formatVersion -ne 2 -or $current.version -ne 60 -or $current.schemaVersion -ne 38 -or
           $current.hostConfigSha256 -cne (Get-R60HostConfigHash $Pin) -or $current.appVersion -cne $Pin.appVersion -or
           $current.baselineId -cne $Pin.baselineId -or $current.buildId -cne $Pin.buildId -or
           $current.backendSha256 -cne $Pin.backendSha256 -or $current.manifestSha256 -cne $Pin.manifestSha256 -or
           $current.feedLaunchHash -cne (Get-R60FeedLaunchHash $Pin)){throw 'Current runtime service receipt does not match the protected target identity.'}
        $records=@($current.processes)
    }
    Assert-R60RecordedServices $Trial $Pin $records $Repository
    $records
}
function Start-R60Services([string]$Trial,$Pin,[string]$Repository) {
    $runtime=Join-Path $Trial 'local/runtime';[void][IO.Directory]::CreateDirectory($runtime)
    $started=[Collections.Generic.List[object]]::new()
    try {
        $connection=[Data.Common.DbConnectionStringBuilder]::new()
        $connection.set_ConnectionString([IO.File]::ReadAllText((Join-Path $Repository '.artifacts/identity-social-followup/server/test-connection.txt')).Trim())
        if($connection['Server'] -cne '127.0.0.1' -or [int]$connection['Port'] -ne 3307 -or $connection['Database'] -cne 'astraloath_uid_20261128'){throw 'Existing player database target differs.'}
        # Only reopen the established engine/data directory. Never initialize/restore/stop MySQL here.
        . (Join-Path $Repository '.artifacts/windows-r38/server/Cutover.Common.ps1')
        . (Join-Path $Repository '.artifacts/windows-r38/server/Runtime.Common.ps1')
        $context=Get-R38RuntimeContext;$context.Output=$runtime
        $null=Ensure-R38RuntimeMySql $context -BootId ('r60-'+[guid]::NewGuid().ToString('N'))
        # Only Activate performs the rehearsed main migration. A normal launcher
        # refuses schema37 rather than silently upgrading player data.
        Assert-R60SchemaJournal @(Get-R60Journal $Repository 'astraloath_uid_20261128') @($Pin.expectedJournal) 38
        $api=Get-UpgradeListener 7852;$feed=Get-UpgradeListener 5392
        if($api){$null=Get-UpgradeProcess 7852 $Trial}
        if($feed){$null=Get-R60Process 5392 $Trial $Pin $Repository}
        if(!$api) {
            $dotnet=Join-Path $Repository '.tools/dotnet/dotnet.exe';$dll=Join-Path $Trial 'backend/AstralOath.Server.dll'
            $log=Join-Path $runtime ('host-'+[guid]::NewGuid().ToString('N'))
            $settings=Get-R60HostSettings $Pin
            $settings['ConnectionStrings__MySql']=$connection.get_ConnectionString();$settings['DOTNET_ROOT']=Split-Path $dotnet
            $process=Start-Process -FilePath $dotnet -ArgumentList ('"'+$dll+'"') -WorkingDirectory (Split-Path $dll) -Environment $settings -WindowStyle Hidden -PassThru -RedirectStandardOutput "$log.out" -RedirectStandardError "$log.err"
            $record=New-R60ProcessRecord $process 7852 $dotnet ('"?'+[regex]::Escape($dll)+'"?\s*$') $Pin.backendSha256
            $started.Add($record)
            Write-R60Json (Join-Path $runtime 'isolated-host.json') @{pid=$process.Id;startUtcTicks=[string]$process.StartTime.ToUniversalTime().Ticks;sha256=$Pin.backendSha256.ToUpperInvariant()}
            Write-R60Json (Join-Path $runtime 'HostConfig.json') @{formatVersion=1;schemaVersion=38;buildId=$Pin.buildId;
                settings=(Get-R60HostSettings $Pin);sha256=(Get-R60HostConfigHash $Pin);host=$record}
            Wait-R60Ready $process 7852 {
                $value=Invoke-RestMethod "$($Pin.gameUrl)/api/entry/version" -NoProxy -TimeoutSec 4
                if($value.realmId -cne $Pin.realmId -or $value.minimumAppVersion -cne $Pin.appVersion){throw 'Host mismatch.'}
            }
        }
        if(!$feed) {
            $python=Join-Path $Repository '.tools/python/cpython-3.12.12-windows-x86_64-none/python.exe'
            $log=Join-Path $runtime ('feed-'+[guid]::NewGuid().ToString('N'))
            Assert-R60NoReparse (Join-Path $Repository '.artifacts/releases')
            $process=Start-Process -FilePath $python -ArgumentList @(Get-R60FeedArguments $Trial $Repository) -WindowStyle Hidden -PassThru -RedirectStandardOutput "$log.out" -RedirectStandardError "$log.err"
            $record=New-R60ProcessRecord $process 5392 $python (Get-R60FeedPattern $Trial $Repository) (Get-R60FeedLaunchHash $Pin)
            $started.Add($record)
            Write-R60Json (Join-Path $runtime 'isolated-feed.json') $record
            Wait-R60Ready $process 5392 {$null=Test-R60Online $Trial $Pin $Repository}
        }
        $online=Test-R60Online $Trial $Pin $Repository
        $records=@(Get-R60ServiceRecords $Trial $Pin $Repository)
        Write-R60Json (Join-Path $runtime 'ServiceState.json') @{formatVersion=2;version=60;schemaVersion=38;hostConfigSha256=(Get-R60HostConfigHash $Pin);appVersion=$Pin.appVersion;
            baselineId=$Pin.baselineId;buildId=$Pin.buildId;backendSha256=$Pin.backendSha256;manifestSha256=$Pin.manifestSha256;feedLaunchHash=(Get-R60FeedLaunchHash $Pin);processes=$records}
        $online
    } catch {
        $errors=[Collections.Generic.List[Exception]]::new();$errors.Add($_.Exception)
        for($i=$started.Count-1;$i -ge 0;$i--){try{Stop-R60OwnedProcess $started[$i]}catch{$errors.Add($_.Exception)}}
        throw [AggregateException]::new('R60 startup failed; owned service cleanup errors are retained.',$errors)
    }
}
