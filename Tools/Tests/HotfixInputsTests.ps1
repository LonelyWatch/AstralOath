#requires -Version 7.4
# 无参数。以隔离工程验证补发输入的预检、复原和原有门禁，成功返回 string，失败抛错。
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$repo = [IO.Path]::GetFullPath("$PSScriptRoot/../..")
$root = Join-Path $repo ('.artifacts\HotfixTests\Inputs' + [guid]::NewGuid().ToString('N'))
$mirror = "$root\.artifacts\UnityPackWindows"
$privateDir = "$root\UserSettings\HotfixInputs\Win64"
$base = "$root\Baseline"
$code = 'Assets/Game/Bootstrap/Native.cs'
$plugin = 'Assets/Plugins/Android/Audio.java'
$editor = 'Assets/Game/Editor/ArtifactArtAuthor.cs'
$paths = 'Config/NameMap.json'
$hot = 'Assets/Game/Business/Change.cs'
$id = '11111111111111111111111111111111'

# Path（string）指定夹具文件，Text（string）是测试内容。写入后返回 string 形式的 SHA-256。
function Write-FixtureInput([string]$Path, [string]$Text) {
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($Path))
    [IO.File]::WriteAllText($Path, $Text)
    return (Get-FileHash -LiteralPath $Path).Hash.ToLowerInvariant()
}

# Action（scriptblock）为待拒绝的操作，Expected（string）为预期异常片段。无返回值。
function Assert-InputRejected([scriptblock]$Action, [string]$Expected) {
    try { & $Action }
    catch { if (!$_.Exception.Message.Contains($Expected)) { throw }; return }
    throw "Expected refusal: $Expected"
}

[void][IO.Directory]::CreateDirectory("$root\Tools\Hotfix")
Copy-Item -LiteralPath "$repo\Tools\Hotfix\Inputs.ps1" -Destination "$root\Tools\Hotfix\Inputs.ps1"
. "$repo\Tools\Content\PlayerInputs.ps1"
. "$root\Tools\Hotfix\Inputs.ps1"
$owner = @{repository=$root; variant='Win64'; tool='BuildPackage'} | ConvertTo-Json
$null = Write-FixtureInput "$mirror\PackageOwner.json" $owner
$null = Write-FixtureInput "$mirror\Packages\manifest.json" '{"dependencies":{}}'
$null = Write-FixtureInput "$mirror\Config\HotUpdate\assemblies.json" '{"assemblies":["Example.Hot"]}'
$null = Write-FixtureInput "$mirror\Assets\Game\Business\App.asmdef" '{"name":"Example.Hot"}'
$null = Write-FixtureInput "$mirror\$hot" 'latest gameplay'
$old = Write-FixtureInput "$mirror\$code" 'original player'
$oldPaths = Write-FixtureInput "$mirror\$paths" '{"PathMoves":[]}'
$null = Write-FixtureInput "$base\player-baseline.json" (@{baselineId=$id}|ConvertTo-Json)
$index = New-AstralPlayerInputIndex -RepositoryRoot $mirror
$digest = Write-FixtureInput "$base\PlayerInputs.json" ($index | ConvertTo-Json -Depth 8)
$source = Write-FixtureInput "$root\$code" 'reissued player'
$null = Write-FixtureInput "$mirror\$code" 'reissued player'
$added = Write-FixtureInput "$root\$plugin" 'new plugin'
$null = Write-FixtureInput "$mirror\$plugin" 'new plugin'
$null = Write-FixtureInput "$privateDir\$old.bin" 'original player'
$null = Write-FixtureInput "$privateDir\$oldPaths.bin" '{"PathMoves":[]}'
$newPaths = Write-FixtureInput "$root\$paths" '{"PathMoves":[],"rev":2}'
$null = Write-FixtureInput "$mirror\$paths" '{"PathMoves":[],"rev":2}'
$author = Write-FixtureInput "$root\$editor" 'editor-only art importer'
$null = Write-FixtureInput "$mirror\$editor" 'editor-only art importer'
$rules = @{formatVersion=1;variant='Win64';baselineId=$id;playerInputsSha256=$digest;entries=@(
    @{path=$code;sourceSha256=$source;originalSha256=$old}
    @{path=$plugin;sourceSha256=$added;originalSha256=$null}
    @{path=$paths;sourceSha256=$newPaths;originalSha256=$oldPaths}
    @{path=$editor;sourceSha256=$author;originalSha256=$null}
)}
$null = Write-FixtureInput "$privateDir\Profile.json" ($rules|ConvertTo-Json -Depth 6)
$call = @{Workspace=$mirror; Profile=$privateDir; Baseline=$base}
Assert-InputRejected { Restore-HotfixInputs -Workspace $root -Profile $privateDir -Baseline $base } '隔离'
Assert-InputRejected { Assert-AstralPlayerInputs -RepositoryRoot $mirror -IndexPath "$base\PlayerInputs.json" } 'Native player inputs changed'
$null = Write-FixtureInput "$mirror\$plugin" 'unapproved plugin'
Assert-InputRejected { Restore-HotfixInputs @call } $plugin
if ([IO.File]::ReadAllText("$mirror\$code") -cne 'reissued player') { throw 'Partial change before preflight finished.' }
$null = Write-FixtureInput "$mirror\$plugin" 'new plugin'
$null = Write-FixtureInput "$root\$code" 'unapproved source'
Assert-InputRejected { Restore-HotfixInputs @call } $code
$null = Write-FixtureInput "$root\$code" 'reissued player'
$null = Write-FixtureInput "$privateDir\$old.bin" 'corrupt'
Assert-InputRejected { Restore-HotfixInputs @call } $code
$null = Write-FixtureInput "$privateDir\$old.bin" 'original player'
$null = Write-FixtureInput "$mirror\PackageOwner.json" '{}'
Assert-InputRejected { Restore-HotfixInputs @call } '归属'
$null = Write-FixtureInput "$mirror\PackageOwner.json" $owner
$null = Write-FixtureInput "$base\PlayerInputs.json" '{}'
Assert-InputRejected { Restore-HotfixInputs @call } '母包'
$null = Write-FixtureInput "$base\PlayerInputs.json" ($index | ConvertTo-Json -Depth 8)
$rules.entries[1].path = 'Assets/Plugins/../Escape.java'
$null = Write-FixtureInput "$privateDir\Profile.json" ($rules|ConvertTo-Json -Depth 6)
Assert-InputRejected { Restore-HotfixInputs @call } '路径'
$rules.entries[1].path = $plugin
$rules.entries[2].path = 'Config/HotUpdate/assemblies.json'
$null = Write-FixtureInput "$privateDir\Profile.json" ($rules|ConvertTo-Json -Depth 6)
Assert-InputRejected { Restore-HotfixInputs @call } '路径'
$rules.entries[2].path = $paths
$rules.entries[3].path = 'Assets/Game/Bootstrap/Another.cs'
$null = Write-FixtureInput "$privateDir\Profile.json" ($rules|ConvertTo-Json -Depth 6)
Assert-InputRejected { Restore-HotfixInputs @call } '仅允许'
$rules.entries[3].path = $editor
$null = Write-FixtureInput "$privateDir\Profile.json" ($rules|ConvertTo-Json -Depth 6)
[IO.File]::Move("$mirror\$code", "$mirror\$code.saved")
$null = New-Item -ItemType HardLink -Path "$mirror\$code" -Target "$root\$code"
try { Assert-InputRejected { Restore-HotfixInputs @call } '链接' }
finally { [IO.File]::Delete("$mirror\$code"); [IO.File]::Move("$mirror\$code.saved", "$mirror\$code") }
$plugins = "$mirror\Assets\Plugins"
[IO.Directory]::Move($plugins, "$plugins.saved")
$null = New-Item -ItemType Junction -Path $plugins -Target "$root\Assets\Plugins"
try { Assert-InputRejected { Restore-HotfixInputs @call } '链接' }
finally { [IO.Directory]::Delete($plugins); [IO.Directory]::Move("$plugins.saved", $plugins) }
Restore-HotfixInputs @call
Restore-HotfixInputs @call
Assert-AstralPlayerInputs -RepositoryRoot $mirror -IndexPath "$base\PlayerInputs.json"
if ([IO.File]::Exists("$mirror\$editor") -or ![IO.File]::Exists("$root\$editor") -or
    [IO.File]::ReadAllText("$root\$paths") -cne '{"PathMoves":[],"rev":2}' -or
    [IO.File]::ReadAllText("$mirror\$paths") -cne '{"PathMoves":[]}') { throw 'Editor or mapping projection was incorrect.' }
if ([IO.File]::ReadAllText("$root\$code") -cne 'reissued player' -or [IO.File]::ReadAllText("$root\$plugin") -cne 'new plugin' -or
    [IO.File]::ReadAllText("$mirror\$hot") -cne 'latest gameplay' -or [IO.File]::Exists("$mirror\$plugin")) { throw 'Source or hot content changed.' }
$null = Write-FixtureInput "$mirror\Assets\Plugins\Other.dll" 'another native change'
Restore-HotfixInputs @call
Assert-InputRejected { Assert-AstralPlayerInputs -RepositoryRoot $mirror -IndexPath "$base\PlayerInputs.json" } 'Native player inputs changed'
'PASS: preflight, ownership, links, approved repair, unchanged code and unknown native changes.'
