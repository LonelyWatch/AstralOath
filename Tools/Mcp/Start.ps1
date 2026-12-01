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

$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
. (Resolve-NamePath -Path (Join-Path $repo 'Tools/ProjectEnvironment.ps1') -Executable)
Initialize-AstralProjectEnvironment -RepositoryRoot $repo -WarningAction SilentlyContinue -WarningVariable cacheWarnings | Out-Null
foreach ($warning in $cacheWarnings) {
    [Console]::Error.WriteLine([string]$warning)
}
$python = Join-Path $repo '.tools/mcp-venv/Scripts/python.exe'
if (-not (Test-Path -LiteralPath (Resolve-NamePath -Path $python))) { throw 'Run Tools/Setup-Toolchain.ps1 -WithMcp first.' }
$env:UNITY_MCP_DISABLE_TELEMETRY = 'true'
$env:DISABLE_TELEMETRY = 'true'
$env:PYTHONUTF8 = '1'
$env:PYTHONDONTWRITEBYTECODE = '1'
Set-Location -LiteralPath (Join-Path $PSScriptRoot 'Server')
& (Resolve-NamePath -Path $python -Executable) -m main --transport stdio
exit $LASTEXITCODE
