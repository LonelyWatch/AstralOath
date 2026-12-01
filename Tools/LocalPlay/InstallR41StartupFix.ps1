[CmdletBinding()]
param()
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
$repo=(Resolve-Path (Resolve-NamePath -Path (Join-Path $PSScriptRoot '../..'))).Path
. (Resolve-NamePath -Path (Join-Path $repo 'Tools/ProjectEnvironment.ps1') -Executable)
Initialize-AstralProjectEnvironment -RepositoryRoot $repo|Out-Null
$release=(Resolve-Path (Resolve-NamePath -Path (Join-Path $repo '.artifacts/windows-r41'))).Path
$manifest=Get-Content -LiteralPath (Resolve-NamePath -Path (Join-Path $release 'release/manifest.json')) -Raw|ConvertFrom-Json
if($manifest.version -ne 41){throw 'R41_INSTALL_WRONG_CONTENT_VERSION'}
foreach($name in @('Ensure-R41GameService.ps1','R41Service.Identity.ps1','MySqlProcessIdentity.ps1','R38.Runtime.Common.ps1.in')){
    if(!(Test-Path -LiteralPath (Resolve-NamePath -Path (Join-Path $PSScriptRoot $name)))){throw 'R41_STARTUP_FIX_SOURCE_INCOMPLETE'}
}
# These are mutable local helpers, separate from the signed release and client mother files.
$files=@(
    @('ServiceLauncher.cpp',(Join-Path $release 'local/Play.cpp')),
    @('Start-R41Trial.ps1.in',(Join-Path $release 'local/start-play.ps1')),
    @('R38.Runtime.Common.ps1.in',(Join-Path $repo '.artifacts/windows-r38/server/Runtime.Common.ps1'))
)
foreach($entry in $files){
    $target=[IO.Path]::GetFullPath($entry[1])
    if(!$target.StartsWith((Join-Path $repo '.artifacts')+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)){
        throw 'R41_STARTUP_FIX_TARGET_OUTSIDE_ARTIFACTS'
    }
    Copy-Item -LiteralPath (Resolve-NamePath -Path (Join-Path $PSScriptRoot $entry[0])) -Destination (Resolve-NamePath -Path $target -Write) -Force
}
& (Resolve-NamePath -Path (Join-Path $release 'local/Build-Launcher.ps1') -Executable)
[ordered]@{status='local_helpers_installed';atUtc=[DateTime]::UtcNow.ToString('o');contentVersion=41;
    launcher=(Join-Path $release 'Play-R41.exe');launcherSha256=(Get-FileHash (Resolve-NamePath -Path (Join-Path $release 'Play-R41.exe'))).Hash;
    gameMotherChanged=$false;signedContentChanged=$false}|ConvertTo-Json
