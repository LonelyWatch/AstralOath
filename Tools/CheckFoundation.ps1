#requires -Version 7.0
[CmdletBinding()]
param([switch]$RequireMySql, [switch]$UnityTests)
# AstralOath naming bootstrap
. (& {
    $__nameDirect = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot 'Naming/NonCsRewrite.ps1'))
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
$pwsh = Join-Path $PSHOME 'pwsh.exe'
if (-not (Test-Path -LiteralPath (Resolve-NamePath -Path $pwsh))) { $pwsh = Join-Path $PSHOME 'pwsh' }
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
. (Resolve-NamePath -Path (Join-Path $repo 'Tools/ProjectEnvironment.ps1') -Executable)
Initialize-AstralProjectEnvironment -RepositoryRoot $repo | Out-Null
$dotnet = Join-Path $repo '.tools/dotnet/dotnet.exe'
if (-not (Test-Path -LiteralPath (Resolve-NamePath -Path $dotnet))) { throw 'Run Tools/Setup-Toolchain.ps1 first.' }
if ($RequireMySql -and [string]::IsNullOrWhiteSpace($env:ASTRALOATH_MYSQL_TEST)) {
    throw 'RequireMySql needs ASTRALOATH_MYSQL_TEST for a disposable MySQL 8.4 database.'
}
$env:DOTNET_ROOT = Split-Path $dotnet
Push-Location $repo
try {
    & (Resolve-NamePath -Path $pwsh -Executable) -NoProfile -File (Resolve-NamePath -Path 'Tools/Tests/project-environment.test.ps1')
    if ($LASTEXITCODE) { throw 'Project cache environment tests failed.' }
    & (Resolve-NamePath -Path node -Executable) --test (Resolve-NamePath -Path 'Tools/Tests/validate.test.mjs') (Resolve-NamePath -Path 'Tools/Tests/check-docs.test.mjs') (Resolve-NamePath -Path 'Tests/Tools/PathRulesTests.mjs')
    if ($LASTEXITCODE) { throw 'Validator tests failed.' }
    & (Resolve-NamePath -Path node -Executable) (Resolve-NamePath -Path 'Tools/validate.mjs')
    if ($LASTEXITCODE) { throw 'Project boundaries failed.' }
    & (Resolve-NamePath -Path $dotnet -Executable) restore (Resolve-NamePath -Path 'Server/Tests/AstralOath.Server.Tests.csproj') --locked-mode
    if ($LASTEXITCODE) { throw 'Locked server restore failed.' }
    & (Resolve-NamePath -Path $dotnet -Executable) test (Resolve-NamePath -Path 'Server/Tests/AstralOath.Server.Tests.csproj') -c Release --no-restore
    if ($LASTEXITCODE) { throw 'Server tests failed.' }
    & (Resolve-NamePath -Path $dotnet -Executable) run --project (Resolve-NamePath -Path 'Tests/Content') -c Release
    if ($LASTEXITCODE) { throw 'Content tests failed.' }
    & (Resolve-NamePath -Path $pwsh -Executable) -NoProfile -File (Resolve-NamePath -Path 'Tools/Config/Generate.ps1') -Dotnet $dotnet -VerifyAccessors -CheckClient
    if ($LASTEXITCODE) { throw 'Config generation failed.' }
    & (Resolve-NamePath -Path $pwsh -Executable) -NoProfile -File (Resolve-NamePath -Path 'Tests/Content/ConfigSmoke.ps1')
    if ($LASTEXITCODE) { throw 'Config editing regression failed.' }
    foreach ($regression in @('Tests/Content/BattleHiddenSkills.ps1','Tests/Content/BattleEffectBounds.ps1','Tests/Content/BattleCatalogBounds.ps1','Tests/Content/MessageLf.ps1')) {
        & (Resolve-NamePath -Path $pwsh -Executable) -NoProfile -File (Resolve-NamePath -Path $regression)
        if ($LASTEXITCODE) { throw "Battle catalog contract regression failed: $regression" }
    }
    & (Resolve-NamePath -Path $pwsh -Executable) -NoProfile -File (Resolve-NamePath -Path 'Tools/Protocol/ProtocolSmoke.ps1') -Dotnet $dotnet
    if ($LASTEXITCODE) { throw 'Protocol generation or identity regression failed.' }
    & (Resolve-NamePath -Path $pwsh -Executable) -NoProfile -File (Resolve-NamePath -Path 'Tests/Content/ReleaseSmoke.ps1')
    if ($LASTEXITCODE) { throw 'Release smoke failed.' }
    if ($UnityTests) {
        foreach ($mode in @('EditMode','PlayMode')) {
            & (Resolve-NamePath -Path $pwsh -Executable) -NoProfile -File (Resolve-NamePath -Path 'Tools/Invoke-Unity.ps1') -Mode $mode
            if ($LASTEXITCODE) { throw "Unity $mode failed." }
        }
    }
    if (-not $RequireMySql) { Write-Output 'Database acceptance is separate unless ASTRALOATH_MYSQL_TEST was provided; inspect skipped tests.' }
    Write-Output 'Foundation checks completed; player builds and deployment are separate gates.'
} finally { Pop-Location }
