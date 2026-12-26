#requires -Version 7.0
[CmdletBinding()]
param([string]$SubjectPath = (Join-Path $PSScriptRoot '../Content/PlayerInputs.ps1'))

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$repository = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$runRoot = Join-Path $repository ('.artifacts/PlayerInputs/Run' + [Guid]::NewGuid().ToString('N').Substring(0,12))
[IO.Directory]::CreateDirectory($runRoot) | Out-Null
. ([IO.Path]::GetFullPath($SubjectPath))
$results = [Collections.Generic.List[object]]::new()
$utf8 = [Text.UTF8Encoding]::new($false)

function Write-FixtureFile([string]$Root, [string]$Path, [string]$Text) {
    $destination = Join-Path $Root $Path
    [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($destination)) | Out-Null
    [IO.File]::WriteAllText($destination, $Text, $utf8)
}
function New-Fixture([string]$Name) {
    $root = Join-Path $runRoot $Name
    Write-FixtureFile $root 'Config/HotUpdate/Assemblies.json' '{"assemblies":["Fixture.Hot"]}'
    Write-FixtureFile $root 'Config/NameMap.json' '{"PathMoves":[]}'
    Write-FixtureFile $root 'Packages/manifest.json' '{"dependencies":{"fixture.shared":"file:../Shared/Fixture"}}'
    Write-FixtureFile $root 'Packages/packages-lock.json' '{"dependencies":{}}'
    Write-FixtureFile $root 'Shared/Fixture/package.json' '{"name":"fixture.shared"}'
    Write-FixtureFile $root 'Shared/Fixture/Runtime/Shared.cs' 'public class Shared {}'
    Write-FixtureFile $root 'ProjectSettings/ProjectSettings.asset' 'bundleVersion: 1.0.0'
    Write-FixtureFile $root 'ProjectSettings/EditorBuildSettings.asset' "m_Scenes:`n  - enabled: 1`n    path: Assets/Game/Modules/Home/Scenes/GameHome.unity`n    guid: 11111111111111111111111111111111"
    Write-FixtureFile $root 'Assets/Game/Bootstrap/Bootstrap.asmdef' '{"name":"Fixture.Native"}'
    Write-FixtureFile $root 'Assets/Game/Bootstrap/PcWindow.cs' 'public class PcWindow { int width = 1; }'
    Write-FixtureFile $root 'Assets/Game/Bootstrap/PcWindow.cs.meta' 'guid: 99999999999999999999999999999999'
    Write-FixtureFile $root 'Assets/Game/Bootstrap/Resources/Entry.txt' 'native entry'
    Write-FixtureFile $root 'Assets/Game/Core/Resources/Core.txt' 'native dynamic resource'
    Write-FixtureFile $root 'Assets/Game/Common/Resources/Common.txt' 'native dynamic resource'
    Write-FixtureFile $root 'Assets/Game/Modules/Fixture/Fixture.asmdef' '{"name":"Fixture.Hot"}'
    Write-FixtureFile $root 'Assets/Game/Modules/Fixture/Fixture.asmdef.meta' 'guid: aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa'
    Write-FixtureFile $root 'Assets/Game/Modules/Fixture/Logic.cs' 'public class Logic {}'
    Write-FixtureFile $root 'Assets/Game/Modules/Fixture/Logic.cs.meta' 'guid: bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb'
    Write-FixtureFile $root 'Assets/Game/Modules/Home/Scenes/GameHome.unity' 'm_Asset: {fileID: 1, guid: 22222222222222222222222222222222, type: 3}'
    Write-FixtureFile $root 'Assets/Game/Modules/Home/Scenes/GameHome.unity.meta' 'guid: 11111111111111111111111111111111'
    Write-FixtureFile $root 'Assets/Game/Modules/Fixture/Startup.prefab' 'm_Material: {fileID: 1, guid: 33333333333333333333333333333333, type: 2}'
    Write-FixtureFile $root 'Assets/Game/Modules/Fixture/Startup.prefab.meta' 'guid: 22222222222222222222222222222222'
    Write-FixtureFile $root 'Assets/Game/Modules/Fixture/Startup.mat' 'm_Texture: {fileID: 1, guid: 44444444444444444444444444444444, type: 3}'
    Write-FixtureFile $root 'Assets/Game/Modules/Fixture/Startup.mat.meta' 'guid: 33333333333333333333333333333333'
    Write-FixtureFile $root 'Assets/Game/Modules/Fixture/Startup.png' 'fixture binary texture'
    Write-FixtureFile $root 'Assets/Game/Modules/Fixture/Startup.png.meta' 'guid: 44444444444444444444444444444444'
    Write-FixtureFile $root 'Assets/Game/Modules/Fixture/Business.png' 'unreferenced business texture'
    return $root
}
function Save-Index([string]$Root) {
    $index = New-AstralPlayerInputIndex -RepositoryRoot $Root
    $path = Join-Path $Root 'PlayerInputs.json'
    [IO.File]::WriteAllText($path, ($index | ConvertTo-Json -Depth 8), $utf8)
    return $path
}
function Assert-True([bool]$Value, [string]$Message) { if (-not $Value) { throw $Message } }
function Expect-Rejected([string]$Root, [string]$Index, [string]$Reason) {
    $rejected = $false
    try { Assert-AstralPlayerInputs -RepositoryRoot $Root -IndexPath $Index } catch { $rejected = $true }
    Assert-True $rejected ("Native input change was accepted: " + $Reason)
}
function Case([string]$Name, [scriptblock]$Body) {
    try { & $Body; $results.Add([pscustomobject]@{name=$Name;passed=$true}); Write-Host "PASS $Name" }
    catch { $results.Add([pscustomobject]@{name=$Name;passed=$false;error=$_.Exception.Message}); Write-Host "FAIL $Name : $($_.Exception.Message)" }
}

Case 'UnchangedAndPortable' {
    $root = New-Fixture 'Unchanged'
    $index = Save-Index $root
    Assert-AstralPlayerInputs -RepositoryRoot $root -IndexPath $index
    $first = New-AstralPlayerInputIndex -RepositoryRoot $root
    $second = New-AstralPlayerInputIndex -RepositoryRoot $root
    Assert-True (($first | ConvertTo-Json -Depth 8 -Compress) -ceq ($second | ConvertTo-Json -Depth 8 -Compress)) 'Index is not deterministic.'
    Assert-True ($first.formatVersion -eq 1 -and $first.files.Count -gt 10) 'Index format or native inputs missing.'
    foreach ($entry in $first.files) {
        Assert-True ($entry.path -cmatch '^[\x20-\x7e]+$' -and -not [IO.Path]::IsPathRooted($entry.path) -and -not $entry.path.Contains('\')) 'Non-portable index path.'
        Assert-True ($entry.sha256 -cmatch '^[a-f0-9]{64}$') 'Invalid digest.'
    }
}
foreach ($change in @(
    @{name='PcWindowImplementation';path='Assets/Game/Bootstrap/PcWindow.cs';text='public class PcWindow { int width = 2; }'},
    @{name='NewNativeSource';path='Assets/NewNative/Added.cs';text='public class Added {}'},
    @{name='NewNativeBinary';path='Assets/Plugins/x86_64/NewNative.dll';text='native binary'},
    @{name='PrecompiledOutsidePlugins';path='Assets/Vendor/Managed.dll';text='precompiled managed binary'},
    @{name='NativeFrameworkDirectory';path='Assets/Vendor/Mobile.framework/Mobile';text='native framework binary'},
    @{name='NativeImplementationOutsidePlugins';path='Assets/Vendor/Native.cpp';text='int Native() { return 1; }'},
    @{name='NativeImporter';path='Assets/Game/Bootstrap/PcWindow.cs.meta';text="guid: 99999999999999999999999999999999`nexecutionOrder: 10"},
    @{name='ProjectVersion';path='ProjectSettings/ProjectSettings.asset';text='bundleVersion: 2.0.0'},
    @{name='LocalPackageSource';path='Shared/Fixture/Runtime/Shared.cs';text='public class Shared { int v; }'},
    @{name='PackageLock';path='Packages/packages-lock.json';text='{"dependencies":{"new":"1"}}'},
    @{name='BootstrapResource';path='Assets/Game/Bootstrap/Resources/Entry.txt';text='changed entry'},
    @{name='CoreDynamicResource';path='Assets/Game/Core/Resources/Core.txt';text='changed core'},
    @{name='CommonDynamicResource';path='Assets/Game/Common/Resources/Common.txt';text='changed common'},
    @{name='NativeModuleDynamicResource';path='Assets/Game/Modules/CharacterLab/Resources/CharacterLabUnlit.shader';text='Shader "Native/Changed" {}'},
    @{name='TransitiveSceneTexture';path='Assets/Game/Modules/Fixture/Startup.png';text='changed transitive texture'},
    @{name='AssemblyDefinition';path='Assets/Game/Modules/Fixture/Fixture.asmdef';text='{"name":"Fixture.Hot","allowUnsafeCode":true}'},
    @{name='HotConfiguration';path='Config/HotUpdate/Assemblies.json';text='{"assemblies":["Fixture.Hot","New.Hot"]}'}
)) {
    $caseData = $change
    Case $caseData.name {
        $root = New-Fixture $caseData.name
        $index = Save-Index $root
        Write-FixtureFile $root $caseData.path $caseData.text
        Expect-Rejected $root $index $caseData.name
    }
}
Case 'HotCodeAndBusinessResourceAllowed' {
    $root = New-Fixture 'HotAllowed'
    $index = Save-Index $root
    Write-FixtureFile $root 'Assets/Game/Modules/Fixture/Logic.cs' 'public class Logic { int changed; }'
    Write-FixtureFile $root 'Assets/Game/Modules/Fixture/New.cs' 'public class New {}'
    Write-FixtureFile $root 'Assets/Game/Modules/Fixture/New.cs.meta' 'guid: cccccccccccccccccccccccccccccccc'
    Write-FixtureFile $root 'Assets/Game/Modules/Fixture/Business.png' 'new business texture'
    Write-FixtureFile $root 'Assets/Game/Modules/Fixture/Additional.png' 'new unreferenced business texture'
    Assert-AstralPlayerInputs -RepositoryRoot $root -IndexPath $index
}
Case 'NativePathRenameAndRemoval' {
    $root = New-Fixture 'Renamed'
    $index = Save-Index $root
    [IO.File]::Move((Join-Path $root 'Assets/Game/Bootstrap/PcWindow.cs'), (Join-Path $root 'Assets/Game/Bootstrap/Window.cs'))
    Expect-Rejected $root $index 'same bytes at another path'
    [IO.File]::Delete((Join-Path $root 'Assets/Game/Bootstrap/Window.cs'))
    Expect-Rejected $root $index 'native source deletion'
}
Case 'NestedNativeOwnerOverridesHot' {
    $root = New-Fixture 'Nested'
    Write-FixtureFile $root 'Assets/Game/Modules/Fixture/Native/Native.asmdef' '{"name":"Fixture.NestedNative"}'
    $index = Save-Index $root
    Write-FixtureFile $root 'Assets/Game/Modules/Fixture/Native/New.cs' 'public class NativeChild {}'
    Expect-Rejected $root $index 'nested native assembly'
}
Case 'GuidAssemblyReferenceHotAllowed' {
    $root = New-Fixture 'Asmref'
    Write-FixtureFile $root 'Assets/Referenced/Hot.asmref' '{"reference":"GUID:aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"}'
    Write-FixtureFile $root 'Assets/Referenced/Logic.cs' 'public class Referenced {}'
    $index = Save-Index $root
    Write-FixtureFile $root 'Assets/Referenced/Logic.cs' 'public class Referenced { int v; }'
    Assert-AstralPlayerInputs -RepositoryRoot $root -IndexPath $index
    Write-FixtureFile $root 'Assets/Referenced/Hot.asmref' '{"reference":"Fixture.Native"}'
    Expect-Rejected $root $index 'asmref retargeted'
}
Case 'GeneratedBuildInputsIgnored' {
    $root = New-Fixture 'Generated'
    $index = Save-Index $root
    foreach ($path in @('Assets/Game/HotUpdate.meta','Assets/Game/HotUpdate/Generated.meta','Assets/Game/HotUpdate/Generated/Code/Hot.dll.bytes','Assets/HybridCLR/Generate.meta','Assets/HybridCLR/Generate/AOTGenericReferences.cs','Assets/Game/Bootstrap/Resources/AstralOathPlayerBaseline.json','Assets/Game/Bootstrap/Resources/AstralOathPlayerBaseline.json.meta','Assets/Game/Bootstrap/Resources/AstralOathMinimalContent.json','Assets/Game/Bootstrap/Resources/AstralOathMinimalContent.json.meta')) {
        Write-FixtureFile $root $path 'temporary generated bytes'
    }
    Assert-AstralPlayerInputs -RepositoryRoot $root -IndexPath $index
}
Case 'UnknownOwnerIsNative' {
    $root = New-Fixture 'UnknownOwner'
    Write-FixtureFile $root 'Assets/Unknown/Unknown.asmref' '{"reference":"Unknown.Assembly"}'
    $index = Save-Index $root
    Write-FixtureFile $root 'Assets/Unknown/New.cs' 'public class Unknown {}'
    Expect-Rejected $root $index 'unresolved asmref source must remain native'
}
Case 'ImporterDeclaredPluginWithoutExtension' {
    $root = New-Fixture 'PluginImporter'
    $index = Save-Index $root
    Write-FixtureFile $root 'Assets/Vendor/LibraryData' 'plugin bytes'
    Write-FixtureFile $root 'Assets/Vendor/LibraryData.meta' "guid: 55555555555555555555555555555555`nPluginImporter:`n  serializedVersion: 2"
    Expect-Rejected $root $index 'PluginImporter is native regardless of file extension'
}
Case 'FolderGuidDependencyAndImporterDependency' {
    $root = New-Fixture 'FolderGuid'
    Write-FixtureFile $root 'Assets/Game/Modules/Fixture/Folder.meta' 'guid: 55555555555555555555555555555555'
    Write-FixtureFile $root 'Assets/Game/Modules/Fixture/Folder/Child.png' 'folder dependency'
    Write-FixtureFile $root 'Assets/Game/Modules/Fixture/Startup.png.meta' "guid: 44444444444444444444444444444444`n  source: {guid: 55555555555555555555555555555555}"
    $index = Save-Index $root
    Write-FixtureFile $root 'Assets/Game/Modules/Fixture/Folder/Child.png' 'changed folder dependency'
    Expect-Rejected $root $index 'directory reference through importer metadata'
}
Case 'MappedHotConfigAndStartupScene' {
    $root = New-Fixture 'Mapped'
    Write-FixtureFile $root 'Config/NameMap.json' '{"PathMoves":[{"From":"Config/HotUpdate/assemblies.json","To":"Config/HotUpdate/HotList.json"},{"From":"Assets/Game/Modules/Home/Scenes/GameHome.unity","To":"Assets/Game/Modules/Home/Scenes/Entry.unity"}]}'
    [IO.File]::Move((Join-Path $root 'Config/HotUpdate/Assemblies.json'), (Join-Path $root 'Config/HotUpdate/HotList.json'))
    [IO.File]::Move((Join-Path $root 'Assets/Game/Modules/Home/Scenes/GameHome.unity'), (Join-Path $root 'Assets/Game/Modules/Home/Scenes/Entry.unity'))
    [IO.File]::Move((Join-Path $root 'Assets/Game/Modules/Home/Scenes/GameHome.unity.meta'), (Join-Path $root 'Assets/Game/Modules/Home/Scenes/Entry.unity.meta'))
    $index = Save-Index $root
    Write-FixtureFile $root 'Assets/Game/Modules/Fixture/Logic.cs' 'public class Logic { int v; }'
    Assert-AstralPlayerInputs -RepositoryRoot $root -IndexPath $index
    Write-FixtureFile $root 'Assets/Game/Modules/Fixture/Startup.png' 'mapped startup transitive dependency changed'
    Expect-Rejected $root $index 'mapped startup dependency'
}
Case 'ExternalLocalPackageRejected' {
    $root = New-Fixture 'PackageEscape'
    $index = Save-Index $root
    Write-FixtureFile $root 'Packages/manifest.json' '{"dependencies":{"outside":"file:../../../Outside"}}'
    Expect-Rejected $root $index 'external local package'
}
Case 'YooSceneDoesNotExpandEmbeddedSceneClosure' {
    $root = New-Fixture 'YooScene'
    Write-FixtureFile $root 'ProjectSettings/EditorBuildSettings.asset' "m_Scenes:`n  - enabled: 1`n    path: Assets/Game/Modules/BattleScene/Scenes/BattleScene.unity"
    Write-FixtureFile $root 'Assets/Game/Modules/BattleScene/Scenes/BattleScene.unity' 'm_Asset: {guid: 66666666666666666666666666666666}'
    Write-FixtureFile $root 'Assets/Game/Modules/BattleScene/Res/Business.png' 'Yoo business texture'
    Write-FixtureFile $root 'Assets/Game/Modules/BattleScene/Res/Business.png.meta' 'guid: 66666666666666666666666666666666'
    $index = Save-Index $root
    Write-FixtureFile $root 'Assets/Game/Modules/BattleScene/Res/Business.png' 'hot texture update'
    Assert-AstralPlayerInputs -RepositoryRoot $root -IndexPath $index
    Write-FixtureFile $root 'Assets/Game/Modules/BattleScene/Resources/NativeShader.shader' 'Shader "BuiltIn/Changed" {}'
    Expect-Rejected $root $index 'Resources are embedded even in a hot module'
}
function New-ArtifactFixture([string]$Name) {
    $root = New-Fixture $Name
    $scene = 'Assets/Game/Modules/BattleScene/Scenes/BattleScene.unity'
    $settings = 'ProjectSettings/EditorBuildSettings.asset'
    $catalog = 'Assets/Game/Modules/Home/Configs/ArtifactCatalog.json'
    $reference = 'artifactCatalog: {guid: 66666666666666666666666666666666}'
    [IO.File]::AppendAllLines((Join-Path $root $settings), [string[]]@('', '  - enabled: 1', "    path: $scene", '    guid: 55555555555555555555555555555555'))
    Write-FixtureFile $root $scene $reference
    Write-FixtureFile $root "$scene.meta" 'guid: 55555555555555555555555555555555'
    Write-FixtureFile $root $catalog '{"templates":[]}'
    Write-FixtureFile $root "$catalog.meta" 'guid: 66666666666666666666666666666666'
    return $root
}
$artifactPath = 'Assets/Game/Modules/Home/Configs/ArtifactCatalog.json'
Case 'HotCatalogOnlyThroughEditorBattleScene' {
    $root = New-ArtifactFixture 'BattleOnly'
    $index = Save-Index $root
    $archived = [IO.File]::ReadAllText($index)
    Assert-True ($archived.Contains($artifactPath)) 'The historical full index must still include the catalog.'
    Write-FixtureFile $root $artifactPath '{"templates":[{"id":"ef101"}]}'
    Assert-AstralPlayerInputs -RepositoryRoot $root -IndexPath $index
    Assert-True ([IO.File]::ReadAllText($index) -ceq $archived) 'Archived inputs changed.'
    Write-FixtureFile $root 'Assets/Game/Bootstrap/PcWindow.cs' 'changed native logic'
    Expect-Rejected $root $index 'catalog plus native input'
}
foreach ($edge in @(
    @{name='Startup';path='Assets/Game/Modules/Fixture/Startup.prefab';guid='66666666666666666666666666666666'},
    @{name='Resource';path='Assets/Resources/Entry.asset';guid='66666666666666666666666666666666'},
    @{name='Core';path='Assets/Game/Core/Root.asset';guid='66666666666666666666666666666666'},
    @{name='Scene';path='Assets/Game/Modules/Fixture/Startup.mat';guid='55555555555555555555555555555555'}
)) {
    Case ('CatalogAlsoEmbeddedBy' + $edge.name) {
        $root = New-ArtifactFixture ('Embedded' + $edge.name)
        Write-FixtureFile $root $edge.path ('m_Reference: {guid: ' + $edge.guid + '}')
        $index = Save-Index $root
        Write-FixtureFile $root $artifactPath '{"templates":[{"id":"ef101"}]}'
        Expect-Rejected $root $index 'an embedded dependency must remain pinned'
    }
}
Case 'MalformedAndTraversalIndexRejected' {
    $root = New-Fixture 'UnsafeIndex'
    $index = Save-Index $root
    foreach ($value in @(
        @{formatVersion=2;files=@()},
        @{formatVersion=1;files=@(@{path='../Outside.cs';sha256=('a'*64)})},
        @{formatVersion=1;files=@(@{path='Assets/One.cs';sha256=('a'*64)},@{path='assets/one.cs';sha256=('a'*64)})},
        @{formatVersion=1;files=@(@{path='Assets/One.cs';sha256='invalid'})}
    )) {
        [IO.File]::WriteAllText($index, ($value | ConvertTo-Json -Depth 8), $utf8)
        Expect-Rejected $root $index 'malformed baseline'
    }
}

$failed = @($results | Where-Object { -not $_.passed })
$report = [pscustomobject]@{formatVersion=1;subject=[IO.Path]::GetFullPath($SubjectPath);runRoot=$runRoot;total=$results.Count;passed=$results.Count-$failed.Count;failed=$failed.Count;results=@($results)}
[IO.File]::WriteAllText((Join-Path $runRoot 'Result.json'), ($report | ConvertTo-Json -Depth 8), $utf8)
Write-Host ("Player input tests: {0}/{1} passed. {2}" -f $report.passed,$report.total,(Join-Path $runRoot 'Result.json'))
if ($failed.Count) { exit 1 }
