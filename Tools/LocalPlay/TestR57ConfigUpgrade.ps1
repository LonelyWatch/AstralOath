#requires -Version 7.4
[CmdletBinding()]param()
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
Set-StrictMode -Version Latest
$repo=(Resolve-Path -LiteralPath (Resolve-NamePath -Path (Join-Path $PSScriptRoot '../..'))).Path
. (Resolve-NamePath -Path (Join-Path $PSScriptRoot 'R53Upgrade.Data.ps1') -Executable)
$previous=Join-Path $repo '.artifacts/arena-r56'
$upgradeEvidence=Join-Path $repo '.artifacts/arena-r57'
$upgradePrivate=Join-Path $upgradeEvidence 'private/rehearsal'
[IO.Directory]::CreateDirectory((Resolve-NamePath -Path $upgradePrivate -Write)) | Out-Null
$receipt=Get-Content -LiteralPath (Resolve-NamePath -Path (Join-Path $previous 'r56-fenced-backup.json')) -Raw | ConvertFrom-Json
if ($receipt.onlineBackup -cnotmatch '^r56-fenced-0(30|34)-[0-9-]+\.sql\.dpapi$') {throw 'Expected an R56 fenced backup.'}
Copy-Item -LiteralPath (Resolve-NamePath -Path (Join-Path $previous ('private/upgrade/'+$receipt.onlineBackup))) -Destination (Resolve-NamePath -Path $upgradePrivate -Write) -Force
$db=Restore-R53Rehearsal $receipt
if ($db -cnotmatch '^astraloath_r53_rehearsal_[a-f0-9]{12}$') {throw 'Refusing to exercise a live schema.'}
$upgradeDll=Join-Path $repo '.artifacts/windows-r56/backend/AstralOath.Server.dll'
Invoke-R53Migration $db
$journalSql='SELECT version,HEX(checksum) FROM foundation_migrations ORDER BY version'
$from=@(Invoke-R53Sql $db $journalSql)
if ($from.Count -ne 34) {throw 'Expected the R56 schema before rehearsal.'}
# These two changes exist only in the newly restored disposable database.
Invoke-R53Sql $db "UPDATE hero_growth_item_config SET sort_order=3022 WHERE item_id='ma_elemental_1'; UPDATE hero_growth_item_config SET description='R57 fixture override' WHERE item_id='ma_awakenjump_1';"
$before=Get-R53Progress $db -IncludeAttendance
$expected=Get-R53Progress $db -IncludeAttendance -ProjectR57Defaults
$upgradeDll=Join-Path $repo '.artifacts/windows-r57/backend/AstralOath.Server.dll'
Invoke-R53Migration $db
$landed=@(Invoke-R53Sql $db $journalSql)
$after=Get-R53Progress $db -IncludeAttendance
Assert-LocalUpgradeSchema 57 $from $landed $before $after $expected
$saved=@(Invoke-R53Sql $db "SELECT COUNT(*) FROM hero_growth_item_config WHERE (item_id='ma_elemental_1' AND sort_order=3022) OR (item_id='ma_awakenjump_1' AND description='R57 fixture override') OR (item_id='ma_m8031' AND sort_order=10) OR (item_id='ma_gradejump_1' AND description LIKE '%6★%');")
if ($saved.Count -ne 1 -or $saved[0] -cne '4') {throw 'Default updates or custom values did not survive the R57 upgrade.'}
$shell=@(Invoke-R53Sql $db "SELECT COUNT(*) FROM hero_growth_item_config WHERE item_id='ma_que006' AND subcategory='craft' AND type_label='外壳' AND icon='ma_que006';")
if ($shell.Count -ne 1 -or $shell[0] -cne '1') {throw 'Craft shell category or label differs from the source.'}
Invoke-R53Migration $db
Assert-LocalUpgradeSchema 57 $landed @(Invoke-R53Sql $db $journalSql) $after (Get-R53Progress $db -IncludeAttendance)
$bad=[string[]]$landed.Clone()
$bad[36]+='0'
$rejected=$false
try {Assert-LocalUpgradeSchema 57 $from $bad $before $after $expected}
catch {if ($_.Exception.Message -ne 'R57 configuration migration differs from its source.') {throw}; $rejected=$true}
if (!$rejected) {throw 'An altered migration checksum was accepted.'}
# Check the 037 seed on an operator-defined shell without touching a live database.
Invoke-R53Sql $db "UPDATE hero_growth_item_config SET display_name='R57 shell fixture',type_label='fixture label' WHERE item_id='ma_que006';"
$customShell=Get-R53Progress $db -IncludeAttendance
$seed=[IO.File]::ReadAllText((Resolve-NamePath -Path (Join-Path $repo 'Server/Host/Foundation/Migrations/037_growth_bag_craft_shell.sql')))
Invoke-R53Sql $db $seed | Out-Null
Test-R53Progress $customShell (Get-R53Progress $db -IncludeAttendance)
[ordered]@{testedUtc=[datetime]::UtcNow;schema=$db;fromMigrations=$from.Count;toMigrations=$landed.Count;
    playerAndConfigurationTables=$after.Count;idempotent=$true;customValuesPreserved=$true;
    craftShellInserted=$true;customShellPreserved=$true;rejectsChangedMigration=$true;hostSha256=(Get-FileHash -LiteralPath (Resolve-NamePath -Path $upgradeDll)).Hash} |
    ConvertTo-Json | Tee-Object -FilePath (Join-Path $upgradeEvidence 'config-upgrade-rehearsal.json')
