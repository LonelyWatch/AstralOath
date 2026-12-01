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
#requires -Version 7.4
# The caller supplies the project root. Values from player rows never enter the report.
$upgradeDb = 'astraloath_uid_20261128'
$upgradeEvidence = Join-Path $repo '.artifacts/arena-entry-fix'
$upgradePrivate = Join-Path $upgradeEvidence 'private/upgrade'
$upgradeAdmin = Join-Path $repo '.artifacts/mysql/admin.cnf'
$upgradeBin = Join-Path $repo '.tools/mysql/mysql-8.4.13-winx64/bin'
$upgradeOps = Join-Path $repo 'Server/Ops/Database.ps1'
$upgradeDll = Join-Path $repo '.artifacts/windows-r53/backend/AstralOath.Server.dll'
[IO.Directory]::CreateDirectory((Resolve-NamePath -Path $upgradePrivate -Write)) | Out-Null

function Invoke-R53Sql([string]$Db,[string]$Sql) {
    if ($Db -cnotmatch '^(astraloath_uid_20261128|astraloath_r53_rehearsal_[a-f0-9]+|information_schema)$') { throw 'Unexpected database.' }
    $rows = @($Sql | & (Resolve-NamePath -Path (Join-Path $upgradeBin 'mysql.exe') -Executable) "--defaults-file=$upgradeAdmin" --no-login-paths --protocol=tcp --host=127.0.0.1 --port=3307 "--database=$Db" --default-character-set=utf8mb4 --batch --skip-column-names --raw)
    if ($LASTEXITCODE) { throw "Local database command failed ($LASTEXITCODE)." }
    $rows
}

function Get-R53Progress([string]$Db,[switch]$IncludeAttendance,[switch]$ProjectR57Defaults,[ValidateRange(34,36)][int]$FromMigrationCount=34) {
    $excluded = if ($IncludeAttendance) {"table_name<>'foundation_migrations'"} else {"table_name NOT IN('foundation_migrations','merurin_attendance_claim')"}
    $columns = @(Invoke-R53Sql $Db "SELECT table_name,column_name FROM information_schema.columns WHERE table_schema=DATABASE() AND $excluded AND NOT(table_name='arena_tower_battle' AND column_name='quick') ORDER BY table_name,ordinal_position")
    $fields = [ordered]@{}
    foreach ($line in $columns) {
        $table,$column = $line.Split([char]9)
        if ($table -cnotmatch '^[a-z0-9_]+$' -or $column -cnotmatch '^[a-z0-9_]+$') { throw 'Unexpected database identifier.' }
        if (!$fields.Contains($table)) { $fields[$table] = [Collections.Generic.List[string]]::new() }
        $fields[$table].Add(('hex(cast(`{0}` as binary))' -f $column))
    }
    $sql = [Collections.Generic.List[string]]::new()
    if ($ProjectR57Defaults) {
        if ($Db -cnotmatch '^astraloath_r53_rehearsal_[a-f0-9]{12}$') {throw 'R57 reference projection requires a restored rehearsal schema.'}
        $sql.Add('CREATE TEMPORARY TABLE r57_expected_growth LIKE hero_growth_item_config;')
        $growthColumns=@(foreach ($line in $columns) { $t,$c=$line.Split([char]9); if ($t -ceq 'hero_growth_item_config') { '`'+$c+'`' } })
        if ('`type_label`' -cnotin $growthColumns) {
            $sql.Add("ALTER TABLE r57_expected_growth ADD COLUMN type_label VARCHAR(64) NOT NULL DEFAULT '';")
            $fields['hero_growth_item_config'].Add('hex(cast(`type_label` as binary))')
        }
    }
    $sql.Add("SET SESSION group_concat_max_len=67108864; SET SESSION time_zone='+00:00'; SET TRANSACTION ISOLATION LEVEL REPEATABLE READ; START TRANSACTION WITH CONSISTENT SNAPSHOT;")
    if ($ProjectR57Defaults) {
        $sql.Add(('INSERT INTO r57_expected_growth ({0}) SELECT {0} FROM hero_growth_item_config;' -f ($growthColumns -join ',')))
        foreach ($script in @('035_growth_bag_grade_order.sql','036_growth_potion_descriptions.sql') | Select-Object -Skip ($FromMigrationCount-34)) {
            $updates=[IO.File]::ReadAllText((Resolve-NamePath -Path (Join-Path $repo "Server/Host/Foundation/Migrations/$script")))
            $sql.Add($updates.Replace('UPDATE hero_growth_item_config','UPDATE r57_expected_growth'))
        }
        $shell=[IO.File]::ReadAllText((Resolve-NamePath -Path (Join-Path $repo 'Server/Host/Foundation/Migrations/037_growth_bag_craft_shell.sql')))
        $insert=$shell.IndexOf('INSERT INTO hero_growth_item_config',[StringComparison]::Ordinal)
        if ($insert -lt 0) {throw 'Missing R57 shell default.'}
        $sql.Add($shell.Substring($insert).Replace('hero_growth_item_config','r57_expected_growth'))
    }
    foreach ($table in $fields.Keys) {
        $sourceTable = if ($ProjectR57Defaults -and $table -ceq 'hero_growth_item_config') {'r57_expected_growth'} else {$table}
        $query = ("SELECT '{0}', COUNT(*), SHA2(COALESCE(GROUP_CONCAT(h ORDER BY BINARY h SEPARATOR ''),''),256) FROM (SELECT SHA2(CAST(JSON_ARRAY({1}) AS CHAR),256) h FROM " + '`{2}`' + ') t;') -f $table,($fields[$table] -join ','),$sourceTable
        $sql.Add($query)
    }
    $sql.Add('COMMIT;')
    $rows = @(Invoke-R53Sql $Db ($sql -join [Environment]::NewLine))
    $summary = [ordered]@{}
    foreach ($row in $rows) {
        $table,$count,$hash = $row.Split([char]9)
        if (!$fields.Contains($table) -or $hash -cnotmatch '^[0-9a-f]{64}$' -or [long]$count*64 -ge 67108864) { throw 'Incomplete player data digest.' }
        $summary[$table] = [ordered]@{rows=[long]$count;sha256=$hash}
    }
    if ($summary.Count -ne $fields.Count -or $summary.Count -lt 60) { throw 'Unexpected data table count.' }
    return $summary
}

function Test-R53Progress($Before,$After) {
    if (($Before | ConvertTo-Json -Depth 6 -Compress) -cne ($After | ConvertTo-Json -Depth 6 -Compress)) { throw 'Player progress differs across migration.' }
}

function Assert-LocalUpgradeSchema([int]$Version,[string[]]$OriginalJournal,[string[]]$LandedJournal,$Before,$After,$ExpectedR57=$null) {
    if ($Version -eq 59) {
        $files = @(Get-NameChildItem -LiteralPath (Resolve-NamePath -Path (Join-Path $repo 'Server/Host/Foundation/Migrations')) -Filter '*.sql' -File | Sort-Object Name)
        if ($OriginalJournal.Count -ne 37 -or $LandedJournal.Count -ne 37 -or $files.Count -ne 37) {throw 'R59 requires exactly 37 existing migrations.'}
        for ($i=0; $i -lt $files.Count; $i++) {
            $file = $files[$i]
            $sql = [IO.File]::ReadAllText((Resolve-NamePath -Path $file.FullName)).Replace("`r`n","`n")
            $hash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($sql)))
            $row = "$($file.Name)`t$hash"
            if ($OriginalJournal[$i] -cne $row -or $LandedJournal[$i] -cne $row) {throw "R59 migration identity differs for $($file.Name)."}
        }
        Test-R53Progress $Before $After
        return
    }
    if ($Version -eq 58 -and $OriginalJournal.Count -ne 37) {throw 'R58 requires the complete 037 source schema.'}
    if ($Version -in 57,58) {
        if ($OriginalJournal.Count -notin 34..37 -or $LandedJournal.Count -ne 37) {throw 'Unexpected R57 migration count.'}
        for ($i=0;$i -lt $OriginalJournal.Count;$i++) {
            if ($OriginalJournal[$i] -cne $LandedJournal[$i]) {throw 'An existing migration checksum changed.'}
        }
        $scripts=@('035_growth_bag_grade_order.sql','036_growth_potion_descriptions.sql','037_growth_bag_craft_shell.sql')
        for ($i=0;$i -lt $scripts.Count;$i++) {
            $name=$scripts[$i]
            $sql=[IO.File]::ReadAllText((Resolve-NamePath -Path (Join-Path $repo "Server/Host/Foundation/Migrations/$name"))).Replace("`r`n","`n")
            $digest=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($sql)))
            if ($LandedJournal[34+$i] -cne "$name`t$digest") {throw 'R57 configuration migration differs from its source.'}
        }
        if ($OriginalJournal.Count -eq 37) {Test-R53Progress $Before $After;return}
        if (!$ExpectedR57 -or $ExpectedR57.Count -ne $Before.Count) {throw 'Missing R57 expected data projection.'}
        foreach ($key in $Before.Keys) {
            if ($key -cne 'hero_growth_item_config') {Test-R53Progress $Before[$key] $ExpectedR57[$key]}
        }
        Test-R53Progress $ExpectedR57 $After
        return
    }
    if ($Version -lt 56) {
        if (($OriginalJournal -join ',') -cne ($LandedJournal -join ',')) {throw 'Unexpected schema change.'}
        Test-R53Progress $Before $After
        return
    }
    $expected=@('031_hero_growth.sql','032_hero_growth_seed.sql','033_hero_growth_bag.sql','034_hero_growth_limits.sql')
    if ($OriginalJournal.Count -notin @(30,34) -or $LandedJournal.Count -ne 34) {throw 'Unexpected growth migration count.'}
    for ($i=0; $i -lt $OriginalJournal.Count; $i++) {
        if ($OriginalJournal[$i] -cne $LandedJournal[$i]) {throw 'An existing migration checksum changed.'}
    }
    for ($i=0; $i -lt $expected.Count; $i++) {
        $name,$hash=$LandedJournal[30+$i].Split([char]9)
        if ($name -cne $expected[$i] -or $hash -cnotmatch '^[A-F0-9]{64}$') {throw 'Unexpected growth migration journal.'}
    }
    if ($OriginalJournal.Count -eq 34) {Test-R53Progress $Before $After;return}
    $added=@('hero_growth_awakening_config','hero_growth_item_config','hero_growth_level_config','hero_growth_promotion_config',
        'hero_growth_skill_cost_config','hero_growth_star_limit_config','inventory_hero_growth','inventory_hero_skill')
    if ($After.Count -ne $Before.Count+$added.Count) {throw 'Unexpected new table count.'}
    foreach ($table in $added) {
        if ($Before.Contains($table) -or !$After.Contains($table)) {throw "Missing new growth table: $table"}
    }
    foreach ($table in $Before.Keys) {
        if (!$After.Contains($table)) {throw "Existing table disappeared: $table"}
        Test-R53Progress $Before[$table] $After[$table]
    }
}

function Backup-R53Existing([string]$Label,[ValidateSet(27,29,30,34,35,36,37)][int]$MigrationNumber=27) {
    $name = "$Label-" + $MigrationNumber.ToString('D3') + '-' + [datetime]::UtcNow.ToString('yyyyMMdd-HHmmss') + '.sql'
    $temporary = Join-Path $upgradePrivate $name
    try {
        & (Resolve-NamePath -Path $upgradeOps -Executable) -Action Backup -MySqlBin $upgradeBin -DefaultsFile $upgradeAdmin -Database $upgradeDb -DumpFile $temporary
        $bytes = [IO.File]::ReadAllBytes((Resolve-NamePath -Path $temporary))
        $hash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes))
        $file = "$temporary.dpapi"
        [IO.File]::WriteAllBytes((Resolve-NamePath -Path $file -Write),[Security.Cryptography.ProtectedData]::Protect($bytes,$null,'CurrentUser'))
        $checked = [Security.Cryptography.ProtectedData]::Unprotect([IO.File]::ReadAllBytes((Resolve-NamePath -Path $file)),$null,'CurrentUser')
        if ([Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($checked)) -cne $hash) { throw 'Encrypted backup verification failed.' }
        $receipt = [ordered]@{onlineBackup=[IO.Path]::GetFileName($file);database=$upgradeDb;plaintextBytes=$bytes.Length;plaintextSha256=$hash;snapshotMode='single-transaction';encryption='DPAPI CurrentUser';decryptVerified=$true}
        $receipt | ConvertTo-Json | Set-Content -LiteralPath (Resolve-NamePath -Path (Join-Path $upgradeEvidence "$Label-backup.json") -Write)
        return $receipt
    } finally {
        if (Test-Path -LiteralPath (Resolve-NamePath -Path $temporary)) { Remove-Item -LiteralPath (Resolve-NamePath -Path $temporary -Write -Entry) -Force }
    }
}

function Restore-R53Rehearsal($Receipt) {
    if ($Receipt.database -cne $upgradeDb -or $Receipt.onlineBackup -cnotmatch '^((online|fenced)-027|r54-fenced-029|r55-fenced-030|r56-fenced-0(30|34)|r57-fenced-03[4-7]|r5[89]-fenced-037)-[0-9-]+\.sql\.dpapi$') { throw 'Unexpected backup receipt.' }
    $tag = [guid]::NewGuid().ToString('N').Substring(0,12)
    $db = "astraloath_r53_rehearsal_$tag"
    $user = "r53_restore_$tag"
    $pw = [Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
    $scope = if ((Invoke-R53Sql 'information_schema' 'SELECT @@GLOBAL.partial_revokes') -eq '1') { $db } else { $db.Replace('_','\_') }
    $sql = Join-Path $upgradePrivate "restore-$tag.sql"
    $cnf = Join-Path $upgradePrivate "restore-$tag.cnf"
    $file = Join-Path $upgradePrivate $Receipt.onlineBackup
    $bytes = [Security.Cryptography.ProtectedData]::Unprotect([IO.File]::ReadAllBytes((Resolve-NamePath -Path $file)),$null,'CurrentUser')
    if ([Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes)) -cne $Receipt.plaintextSha256) { throw 'Backup digest mismatch.' }
    try {
        Invoke-R53Sql 'information_schema' ("CREATE DATABASE `u{60}$db`u{60} CHARACTER SET utf8mb4; CREATE USER '$user'@'127.0.0.1' IDENTIFIED BY '$pw'; GRANT SELECT, INSERT, CREATE, REFERENCES ON `u{60}$scope`u{60}.* TO '$user'@'127.0.0.1';")
        [IO.File]::WriteAllBytes((Resolve-NamePath -Path $sql -Write),$bytes)
        [IO.File]::WriteAllText((Resolve-NamePath -Path $cnf -Write),"[client]`nhost=127.0.0.1`nport=3307`nprotocol=tcp`nuser=$user`npassword=$pw`n")
        $errorFile = Join-Path $upgradePrivate "restore-$tag.err"
        $client = Start-Process (Join-Path $upgradeBin 'mysql.exe') -ArgumentList @(('"--defaults-file=' + $cnf + '"'),'--no-login-paths',"--database=$db",'--binary-mode','--skip-force','--skip-reconnect') -RedirectStandardInput $sql -RedirectStandardError $errorFile -WindowStyle Hidden -Wait -PassThru
        if ($client.ExitCode) {
            $errorId = [regex]::Match([IO.File]::ReadAllText((Resolve-NamePath -Path $errorFile)),'ERROR [0-9]+[^:]*:').Value
            throw "Restore failed ($($client.ExitCode)) $errorId"
        }
    } finally {
        foreach ($temp in @($sql,$cnf)) { if (Test-Path -LiteralPath (Resolve-NamePath -Path $temp)) { Remove-Item -LiteralPath (Resolve-NamePath -Path $temp -Write -Entry) -Force } }
        Invoke-R53Sql 'information_schema' "DROP USER IF EXISTS '$user'@'127.0.0.1';"
    }
    return $db
}

function Invoke-R53Migration([string]$Db) {
    if ($Db -cnotmatch '^(astraloath_uid_20261128|astraloath_r53_rehearsal_[a-f0-9]+)$') { throw 'Unexpected migration target.' }
    $connection = [Data.Common.DbConnectionStringBuilder]::new()
    $connection.set_ConnectionString([IO.File]::ReadAllText((Resolve-NamePath -Path (Join-Path $repo '.artifacts/identity-social-followup/server/test-connection.txt'))).Trim())
    if ($connection['Database'] -cne $upgradeDb -or $connection['Server'] -cne '127.0.0.1' -or [int]$connection['Port'] -ne 3307) { throw 'Unexpected existing game database.' }
    if ($Db -cne $upgradeDb) {
        $cfg = @{}
        foreach ($line in [IO.File]::ReadAllLines((Resolve-NamePath -Path $upgradeAdmin))) { if ($line -match '^([^=]+)=(.*)$') { $cfg[$Matches[1].Trim()]=$Matches[2].Trim().Trim('"') } }
        $connection['User ID']=$cfg.user
        $connection['Password']=$cfg.password
        $connection['Database']=$Db
    }
    $log = Join-Path $upgradePrivate ("migrate-" + [guid]::NewGuid().ToString('N'))
    $task = Start-Process (Join-Path $repo '.tools/dotnet/dotnet.exe') -ArgumentList @(('"' + $upgradeDll + '"'),'migrate') -WorkingDirectory (Split-Path $upgradeDll) -Environment @{ConnectionStrings__MySql=$connection.ConnectionString} -WindowStyle Hidden -Wait -PassThru -RedirectStandardOutput "$log.out" -RedirectStandardError "$log.err"
    if ($task.ExitCode) { throw "Database migration failed ($($task.ExitCode))." }
    $landed = @(Invoke-R53Sql $Db "SELECT version FROM foundation_migrations WHERE version LIKE '028%' OR version LIKE '029%' ORDER BY version")
    if ($landed.Count -ne 2) { throw 'Migrations 028 and 029 incomplete.' }
}

function Restore-R52BattleMode([string]$Db,[string[]]$OldFlags) {
    $exists = Invoke-R53Sql $Db "SELECT COUNT(*) FROM information_schema.columns WHERE table_schema=DATABASE() AND table_name='arena_tower_battle' AND column_name='quick'"
    if ($exists -eq '0') { Invoke-R53Sql $Db 'ALTER TABLE arena_tower_battle ADD COLUMN quick BOOLEAN NOT NULL DEFAULT FALSE;' }
    foreach ($flag in $OldFlags) {
        if ($flag -cnotmatch '^[A-F0-9]{76}$') { throw 'Unexpected battle identifier format in the recovery copy.' }
        Invoke-R53Sql $Db "UPDATE arena_tower_battle SET quick=1 WHERE id=UNHEX('$flag');"
    }
    Invoke-R53Sql $Db "DELETE FROM foundation_migrations WHERE version='028_arena_manual_battles.sql';"
    $restored = @(Invoke-R53Sql $Db "SELECT HEX(id) FROM arena_tower_battle WHERE quick=1 ORDER BY id")
    if (($restored -join ',') -cne ($OldFlags -join ',')) { throw 'Battle-mode recovery did not match the backup.' }
}
