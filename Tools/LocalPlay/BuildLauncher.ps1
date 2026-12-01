[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $OutputDirectory
)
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

$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Resolve-NamePath -Path (Join-Path $PSScriptRoot '../..'))).Path
. (Resolve-NamePath -Path (Join-Path $repo 'Tools/ProjectEnvironment.ps1') -Executable)
Initialize-AstralProjectEnvironment -RepositoryRoot $repo
$output = [IO.Directory]::CreateDirectory((Resolve-NamePath -Path $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory) -Write)).FullName
$intermediate = [IO.Directory]::CreateDirectory((Resolve-NamePath -Path (Join-Path $repo '.artifacts/LocalPlay/x64') -Write)).FullName
$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio/Installer/vswhere.exe'
$visualStudio = & (Resolve-NamePath -Path $vswhere -Executable) -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (!$visualStudio) { throw 'Install the Visual Studio C++ x64 build tools.' }
& (Resolve-NamePath -Path (Join-Path $visualStudio 'Common7/Tools/Launch-VsDevShell.ps1') -Executable) -Arch amd64 -HostArch amd64 -SkipAutomaticLocation
$exe = Join-Path $output 'AstralOath-Play.exe'
$obj = Join-Path $intermediate 'Play.obj'
& (Resolve-NamePath -Path cl.exe -Executable) /nologo /O1 /MT /GS /W4 /WX /EHsc /std:c++17 /utf-8 (Resolve-NamePath -Path (Join-Path $PSScriptRoot 'Play.cpp')) "/Fo$obj" "/Fe$exe" /link /SUBSYSTEM:WINDOWS /MACHINE:X64 /Brepro user32.lib
if ($LASTEXITCODE -ne 0) { throw "Building the Windows x64 launcher failed ($LASTEXITCODE)." }
Get-Item -LiteralPath (Resolve-NamePath -Path $exe)
